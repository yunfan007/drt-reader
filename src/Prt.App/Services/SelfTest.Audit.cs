using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shell;
using Perisc.Safety;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Export;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>自检用例组：审计落盘 / 损坏行 / 并发 / 降级 / 接管（<see cref="SelfTest"/> 的 partial）。</summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：审计落盘 / 损坏行 / 并发 / 降级 / 接管。</summary>
    private static void RunAuditCases(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Audit))
        {
            return;
        }

        // 35. 审计落盘：顺序与调用一致，且校验文件同步生成（4.4 / 6.1.6）。
        //     回归点——改造前待写队列每次入队都整文件重写（整体 O(n²)）且全程持状态锁；
        //     改成追加式之后，落盘顺序仍必须与调用顺序一致（审计文件的"时间升序"是查询前提）。
        runner.Check("审计落盘：顺序与调用一致且校验文件同步生成", () => AuditCase35());

        // 36. 审计损坏行：跳过 + 计数 + 留痕 + 不抛异常（D-18 / 6.1.6）。
        //     回归点——改造前用 DateTimeOffset.Parse 解析审计文件的每一行，异常被外层空 catch 吞掉，
        //     结果是"这行不见了"却没有任何痕迹：审计文件被改过也看不出来。
        runner.Check("审计损坏行：跳过、计数并留痕（D-18）", () => AuditCase36());

        // 37. 审计并发：状态查询不与磁盘 I/O 争同一把锁（D-28 的可观测效果）。
        //     回归点——改造前磁盘写入在状态锁内进行，磁盘一慢，连"读一下待写条数"都要排队等它。
        runner.Check("审计并发：状态查询不被磁盘 I/O 拖住（D-28）", () => AuditCase37());

        // 38. 审计写入失败：入待写队列、降级可见、释放后不丢（2.6.1 / 4.10 第 5 条）。
        //     造一个必然写不进的落点：把审计目录指到"以文件充当目录分量"的非法路径。
        runner.Check("审计写入失败：降级可见且释放不丢队列（2.6.1 / 4.10 第 5 条）", () => AuditCase38());

        // 38b. 降级副本必须是副本（缺陷 B）：写入失败时给待写队列造一条"降级版"记录，
        //      不得把调用方手里那条改成 AuditUnavailable——改造前 `(AuditRecord)record` 只是别名，
        //      于是在 _gate 内改了原件，其它线程读到的是被降级过的 Code。
        runner.Check("审计降级副本：调用方传入的记录不被改写（2.6.1 / 缺陷 B）", () => AuditCase38b());

        // 38c. 降级必须看得见（缺陷 C）：写不进去时能说出一句话，失败次数计入通道计数。
        runner.Check("审计降级可见出口：DescribeDegradation 有事实、通道失败计数增加（2.6.1 / 缺陷 C）",
            () => AuditCase38c());

        // 38d. 降级事实必须可导出：补写成功后日志里有一条 audit-degradation-summary。
        runner.Check("审计降级可导出：补写成功后日志出现 audit-degradation-summary（2.6.1 / 缺陷 C）",
            () => AuditCase38d());

        // 40. 完整性水位：尾部追加必须判为不完整（缺陷 D）。
        runner.Check("完整性格局：尾部追加被 VerifyIntegrity 判为 false（2.6.2 / 缺陷 D）", () => AuditCase40());

        // 39. 遗留待写队列接管（4.10 第 5 条）：崩溃 / 断电后未落盘的记录，下次启动要接着写。
        //     同时验"待写缓冲不被当成当日分片读入"——audit-buffer.jsonl 也匹配 audit-*.jsonl 的通配模式。
        runner.Check("审计遗留待写队列被接管且缓冲不被当作分片（4.10 第 5 条）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(dir, "创建自检临时目录"));

                // 预置一份"上次进程留下的"待写日志：两行合法 + 一行损坏。
                var pending = new StringBuilder();
                for (var i = 0; i < 2; i++)
                {
                    pending.AppendLine(AuditJson.Serialize(new AuditRecord(
                        "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.AuditUnavailable,
                        AuditLayer.Arm, detail: "buffered-" + i.ToString(CultureInfo.InvariantCulture),
                        auditDegraded: true, time: manual.Now())));
                }
                pending.AppendLine("{ 损坏的一行");
                Fixture(SafeRuntime.File.WriteText(Path.Combine(dir, "audit-buffer.jsonl"), pending.ToString(), "预置待写审计缓冲"));

                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                if (store.PendingCount != 2)
                {
                    throw new InvalidOperationException($"接管到的待写条数应为 2，实际 {store.PendingCount}");
                }
                if (store.DamagedLines != 1)
                {
                    throw new InvalidOperationException($"待写日志里的损坏行应计 1 行，实际 {store.DamagedLines}");
                }

                // 缓冲是"尚未落盘"，不得出现在查询结果里——否则用户看到的审计会混进一批没落地的东西。
                var records = store.Query(new AuditQuery());
                if (records.Count != 0)
                {
                    throw new InvalidOperationException(
                        $"待写缓冲被当作分片读入：查询返回了 {records.Count} 条尚未落盘的记录");
                }

                return "接管 2 条待写记录、计 1 行损坏；缓冲未被当作分片读入";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(dir, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
        });
    }

    /// <summary>用例 35：审计落盘：顺序与调用一致且校验文件同步生成</summary>
    private static string AuditCase35()
    {
            var dir = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(dir, "创建自检临时目录"));
                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                const int count = 100;
                for (var i = 0; i < count; i++)
                {
                    manual.Advance(TimeSpan.FromMilliseconds(10));
                    var outcome = store.TryAppend(new AuditRecord(
                        "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                        detail: "seq-" + i.ToString("D3", CultureInfo.InvariantCulture), time: manual.Now()));
                    if (outcome != AuditWriteOutcome.Written)
                    {
                        throw new InvalidOperationException($"第 {i} 条未即时落盘：{outcome}");
                    }
                }

                var shards = Fixture(SafeRuntime.File.EnumerateFiles(dir, "audit-*.jsonl", "枚举审计分片"));
                if (shards.Length != 1)
                {
                    throw new InvalidOperationException($"当日分片数量异常：{shards.Length}");
                }
                if (!Fixture(SafeRuntime.File.Exists(Path.ChangeExtension(shards[0], ".sha256"))))
                {
                    throw new InvalidOperationException("分片没有配套校验文件（6.1.6 完整性的前提）");
                }

                var order = new List<string>();
                foreach (var line in Fixture(SafeRuntime.File.ReadLines(shards[0])))
                {
                    if (line.Length == 0)
                    {
                        continue;
                    }
                    if (!AuditJson.TryDeserialize(line, out var record))
                    {
                        throw new InvalidOperationException("自检写入的审计行反解析失败：" + line);
                    }
                    order.Add(record.Detail);
                }

                if (order.Count != count)
                {
                    throw new InvalidOperationException($"落盘条数 {order.Count}，期望 {count}");
                }
                for (var i = 0; i < count; i++)
                {
                    var expected = "seq-" + i.ToString("D3", CultureInfo.InvariantCulture);
                    if (!string.Equals(order[i], expected, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"第 {i} 条落盘顺序不符：{order[i]}，期望 {expected}");
                    }
                }

                return $"{count} 条按调用顺序落盘，分片与校验文件同步生成";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(dir, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>用例 36：审计损坏行：跳过、计数并留痕（D-18）</summary>
    private static string AuditCase36()
    {
            var dir = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(dir, "创建自检临时目录"));
                using (var writer = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir))
                {
                    writer.Initialize();
                    writer.TryAppend(new AuditRecord(
                        "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                        detail: "good-1", time: manual.Now()));
                    manual.Advance(TimeSpan.FromSeconds(1));
                    writer.TryAppend(new AuditRecord(
                        "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                        detail: "good-2", time: manual.Now()));
                }

                var shard = Fixture(SafeRuntime.File.EnumerateFiles(dir, "audit-*.jsonl", "枚举审计分片"))[0];
                // 三类损坏：根本不是 JSON、time 不是时刻、time 是数字（字段类型不符）。
                Fixture(SafeRuntime.File.AppendText(shard, "{ 这不是 JSON\n", "在分片里植入损坏行"));
                Fixture(SafeRuntime.File.AppendText(shard, "{\"time\":\"不是时刻\",\"program\":\"x\"}\n", "在分片里植入损坏行"));
                Fixture(SafeRuntime.File.AppendText(shard, "{\"time\":12345,\"program\":\"x\"}\n", "在分片里植入损坏行"));

                // 此处**不**调 Initialize：分片已被改动，完整性校验会（正确地）判为不完整并触发升级，
                // 那会再往分片里写记录，干扰本用例的计数。这里只验"读的时候怎么处理坏行"。
                using var reader = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                var records = reader.Query(new AuditQuery());

                if (records.Count != 2)
                {
                    throw new InvalidOperationException($"完好记录应为 2 条，实际 {records.Count} 条");
                }
                if (reader.DamagedLines != 3)
                {
                    throw new InvalidOperationException($"损坏行计数应为 3，实际 {reader.DamagedLines}");
                }

                // 元记录必须已经落到分片里——"文件被改过"这件事要留痕，否则篡改无从察觉。
                var reported = false;
                foreach (var line in Fixture(SafeRuntime.File.ReadLines(shard)))
                {
                    if (line.Contains("audit-damaged-lines", StringComparison.Ordinal))
                    {
                        reported = true;
                    }
                }
                if (!reported)
                {
                    throw new InvalidOperationException("发现损坏行后未写入 audit-damaged-lines 元记录");
                }

                return "3 行损坏被跳过并计数，元记录已留痕，查询未抛异常";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(dir, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>用例 37：审计并发：状态查询不被磁盘 I/O 拖住（D-28）</summary>
    private static string AuditCase37()
    {
            var dir = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(dir, "创建自检临时目录"));

                // 造一份足够大的分片，让"一次扫描"真的持续一段时间（约数百毫秒）。
                // 否则扫描瞬间结束，本用例失去区分力。
                const int filler = 40000;
                var stamp = manual.Now().LocalDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                var shard = Path.Combine(dir, $"audit-{stamp}.jsonl");
                var text = new StringBuilder(filler * 192);
                for (var i = 0; i < filler; i++)
                {
                    text.AppendLine(AuditJson.Serialize(new AuditRecord(
                        "selftest", "FS-01", "C:/filler.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                        detail: "filler-" + i.ToString("D6", CultureInfo.InvariantCulture), time: manual.Now())));
                }
                Fixture(SafeRuntime.File.WriteText(shard, text.ToString(), "预置审计并发用例的大分片"));

                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);

                var scanned = -1;
                var ioMs = 0.0;
                Exception? workerError = null;
                var worker = new Thread(() =>
                {
                    try
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        scanned = store.Query(new AuditQuery()).Count;
                        watch.Stop();
                        ioMs = watch.Elapsed.TotalMilliseconds;
                    }
                    catch (Exception ex)
                    {
                        workerError = ex;
                    }
                })
                {
                    IsBackground = true,
                };
                worker.Start();

                // 采样：每 256 次取一个，既覆盖整个扫描窗口，也不必存下全部样本。
                var latencies = new List<long>(8192);
                var iterations = 0;
                while (worker.IsAlive)
                {
                    iterations++;
                    if ((iterations & 0xFF) != 0)
                    {
                        continue;
                    }

                    var tick = System.Diagnostics.Stopwatch.GetTimestamp();
                    _ = store.PendingCount;
                    _ = store.Degraded;
                    _ = store.HasPendingBacklog;
                    var micros = (System.Diagnostics.Stopwatch.GetTimestamp() - tick) * 1_000_000L
                                 / System.Diagnostics.Stopwatch.Frequency;
                    if (latencies.Count < 8192)
                    {
                        latencies.Add(micros);
                    }
                }
                worker.Join();

                if (workerError is not null)
                {
                    throw new InvalidOperationException("并发扫描抛出异常：" + workerError.Message);
                }
                if (scanned != filler)
                {
                    throw new InvalidOperationException($"扫描条数 {scanned}，期望 {filler}");
                }
                if (latencies.Count < 200)
                {
                    throw new InvalidOperationException($"并发窗口过短（仅采样 {latencies.Count} 次），本用例无法判定");
                }

                // 取 p95 而非最大值：偶发的一次线程调度延迟不代表锁被争用。
                // 若状态查询与磁盘 I/O 共用一把锁，则**落在扫描窗口内的每一次**读取都要等整次扫描结束，
                // p95 会直接跳到与扫描同量级——这正是本用例要区分的情形。
                latencies.Sort();
                var p95 = latencies[(int)(latencies.Count * 0.95)];
                if (ioMs >= 20 && (p95 > 20_000 || p95 > ioMs * 1000.0 * 0.25))
                {
                    throw new InvalidOperationException(
                        $"状态查询被磁盘 I/O 拖住：p95 {p95 / 1000.0:0.0} ms，" +
                        $"占整次扫描（{ioMs:0} ms）的 {p95 / (ioMs * 1000.0):P0}——两者仍在同一临界区");
                }

                return $"扫描 {filler} 条耗时 {ioMs:0} ms；其间采样 {latencies.Count} 次状态查询，" +
                       $"p95 {p95 / 1000.0:0.00} ms、最慢 {latencies[^1] / 1000.0:0.00} ms（未随 I/O 阻塞）";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(dir, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>用例 38：审计写入失败：降级可见且释放不丢队列（2.6.1 / 4.10 第 5 条）</summary>
    private static string AuditCase38()
    {
            var root = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(root, "创建自检临时目录"));
                var blocker = Path.Combine(root, "blocker");
                Fixture(SafeRuntime.File.WriteText(blocker, "x", "造一个以文件充当目录分量的落点"));
                var dir = Path.Combine(blocker, "audit");

                var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                var outcome = store.TryAppend(new AuditRecord(
                    "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                    detail: "degraded-1", time: manual.Now()));

                if (outcome != AuditWriteOutcome.Buffered)
                {
                    throw new InvalidOperationException($"写入失败时期望 Buffered（Buffer 策略），实际 {outcome}");
                }
                if (store.PendingCount != 1)
                {
                    throw new InvalidOperationException($"待写条数应为 1，实际 {store.PendingCount}");
                }
                if (!store.Degraded)
                {
                    throw new InvalidOperationException("写入失败后状态未置为降级（6.1.4）");
                }
                if (!store.HasPendingBacklog)
                {
                    throw new InvalidOperationException("待写队列非空，但 HasPendingBacklog 为假");
                }

                ReleaseOnce(store);
                ReleaseOnce(store);   // 幂等：第二次释放不得丢队列
                if (store.PendingCount != 1)
                {
                    throw new InvalidOperationException(
                        $"释放丢弃了待写队列（剩 {store.PendingCount} 条）——违反 4.10 第 5 条");
                }

                return "失败判为 Buffered、降级状态可见；两次释放后待写队列仍为 1 条";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(root, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>
    /// 用例 40：完整性必须防"往后加"（缺陷 D）——校验文件记水位，最后一条区间的 end
    /// 必须等于文件长度；往 `.jsonl` 尾部追加一段后，VerifyIntegrity 必须返回 false。
    /// </summary>
    private static string AuditCase40()
    {
            var root = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(root, "创建自检临时目录"));
                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", root);
                store.Initialize();

                for (var i = 0; i < 3; i++)
                {
                    var outcome = store.TryAppend(new AuditRecord(
                        "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                        detail: $"integrity-{i}", time: manual.Now()));
                    if (outcome != AuditWriteOutcome.Written)
                    {
                        throw new InvalidOperationException($"第 {i + 1} 条写入未落盘（{outcome}）——演练前提不成立");
                    }
                }

                if (!store.VerifyIntegrityNow())
                {
                    throw new InvalidOperationException("正常写入后完整性校验不通过——判据过严或校验文件未生成");
                }

                // 尾部追加：旧口径下这段既不在区间里、也不改任何已有哈希，验完照样 true。
                var shard = Path.Combine(root, $"audit-{AuditShardWriter.ShardStamp(manual.Now())}.jsonl");
                if (!File.Exists(shard))
                {
                    throw new InvalidOperationException($"找不到分片 {shard}——演练前提不成立");
                }
                var before = new FileInfo(shard).Length;
                File.AppendAllText(shard, "{\"tamper\":1}\n", new System.Text.UTF8Encoding(false));
                var after = new FileInfo(shard).Length;
                if (after <= before)
                {
                    throw new InvalidOperationException("追加没有改变文件长度——演练前提不成立");
                }

                if (store.VerifyIntegrityNow())
                {
                    throw new InvalidOperationException(
                        $"尾部追加 {after - before} 字节后完整性校验仍通过——水位断言缺失（缺陷 D）");
                }

                return $"正常写入校验通过；尾部追加 {after - before} 字节（{before} → {after}）后判为不完整";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(root, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>
    /// 在审计目录里找那条降级汇总元记录：找到返回原始行，找不到返回 <c>null</c>。
    /// <para>
    /// 用 <see cref="FileShare.ReadWrite"/> 打开：补写定时器可能正在写同一个分片，
    /// 独占打开会让"只是还没写出来"变成"读文件抛异常"，把等待变成误判失败。
    /// </para>
    /// </summary>
    private static string? FindDegradationSummary(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return null;
        }

        foreach (var file in Directory.GetFiles(dir, "*.jsonl", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (line.Contains("audit-degradation-summary", StringComparison.Ordinal))
                {
                    return line;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 用例 38d：降级汇总必须成为**审计日志里可导出的事实**（缺陷 C 的第二个出口）——
    /// 先让落点不可写造成降级，再把落点修好，等补写循环跑一轮，
    /// 日志里应出现一条 <c>audit-degradation-summary</c>，写明本会话降级次数。
    /// </summary>
    private static string AuditCase38d()
    {
            var root = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(root, "创建自检临时目录"));
                var blocker = Path.Combine(root, "blocker");
                Fixture(SafeRuntime.File.WriteText(blocker, "x", "造一个以文件充当目录分量的落点"));
                var dir = Path.Combine(blocker, "audit");

                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                var outcome = store.TryAppend(new AuditRecord(
                    "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                    detail: "degradation-summary", time: manual.Now()));
                if (outcome == AuditWriteOutcome.Written)
                {
                    throw new InvalidOperationException("落点不可写却返回 Written——演练前提不成立");
                }

                // 修好落点：删掉挡路的文件，换成真目录。补写定时器按 RetryPeriod（3 秒）触发，
                // 这里最多等 12 秒；等不到即判失败（不静默放过）。
                Fixture(SafeRuntime.File.Delete(blocker, "移除挡路文件"));
                Fixture(SafeRuntime.File.CreateDirectory(dir, "建立可写的审计目录"));

                var watch = System.Diagnostics.Stopwatch.StartNew();
                string? summary = null;
                System.Threading.SpinWait.SpinUntil(
                    () => (summary = FindDegradationSummary(dir)) is not null,
                    TimeSpan.FromSeconds(12));

                if (summary is null)
                {
                    throw new InvalidOperationException(
                        "补写成功后审计日志里没有 audit-degradation-summary——降级事实无法导出（缺陷 C）");
                }

                // 审计 JSON 会把非 ASCII 转成 \uXXXX，所以按 JSON 解析取 detail，而不是在原始行上找中文。
                string detail;
                using (var doc = System.Text.Json.JsonDocument.Parse(summary))
                {
                    if (!doc.RootElement.TryGetProperty("detail", out var detailElement))
                    {
                        throw new InvalidOperationException($"降级汇总没有 detail 字段：{summary}");
                    }
                    detail = detailElement.GetString() ?? string.Empty;
                }
                if (!detail.Contains("次审计写入失败", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"降级汇总没有写清次数：{summary}");
                }
                // 汇总记录写完之后，补写流程才在锁外把队列清空；两者之间有一小段窗口，
                // 所以这里再等一次"队列归零"，而不是一看到汇总就断言（避免把时序当缺陷）。
                System.Threading.SpinWait.SpinUntil(() => store.PendingCount == 0, TimeSpan.FromSeconds(5));
                if (store.PendingCount != 0)
                {
                    throw new InvalidOperationException($"补写后待写队列应为空，实际 {store.PendingCount}");
                }

                return $"降级后修复落点，{watch.ElapsedMilliseconds} ms 内出现可导出事实：{summary.Trim()}";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(root, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>
    /// 用例 38c：审计降级必须有可见出口（缺陷 C）——写不进去时，除了内存队列，
    /// 还要能说出一句话（<see cref="AuditStore.DescribeDegradation"/>），
    /// 并把失败次数计入 <see cref="SafetyDiagnostics.AuditChannelFailures"/>。
    /// </summary>
    private static string AuditCase38c()
    {
            var root = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            var failuresBefore = SafetyDiagnostics.AuditChannelFailures;
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(root, "创建自检临时目录"));
                var blocker = Path.Combine(root, "blocker");
                Fixture(SafeRuntime.File.WriteText(blocker, "x", "造一个以文件充当目录分量的落点"));
                var dir = Path.Combine(blocker, "audit");

                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                var outcome = store.TryAppend(new AuditRecord(
                    "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                    detail: "degraded-visible", time: manual.Now()));
                if (outcome == AuditWriteOutcome.Written)
                {
                    throw new InvalidOperationException("落点不可写却返回 Written——演练前提不成立");
                }

                if (store.DegradationEvents <= 0)
                {
                    throw new InvalidOperationException("降级次数仍为 0——降级没有可见出口（缺陷 C）");
                }

                var text = store.DescribeDegradation();
                if (text is null || text.Length == 0)
                {
                    throw new InvalidOperationException("DescribeDegradation 返回空——界面拿不到任何降级事实（缺陷 C）");
                }
                if (!text.Contains("降级", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"出口文案没有说明降级：{text}");
                }

                var failuresAfter = SafetyDiagnostics.AuditChannelFailures;
                if (failuresAfter <= failuresBefore)
                {
                    throw new InvalidOperationException(
                        $"审计通道失败计数未增加（{failuresBefore} → {failuresAfter}）——失败仍只在注释里");
                }

                return $"降级 {store.DegradationEvents} 次；出口文案「{text}」；通道失败计数 {failuresBefore} → {failuresAfter}";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(root, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>
    /// 用例 38b：降级写入必须作用在副本上——调用方传入的 <see cref="AuditRecord"/> 保持原样
    /// （Code 不变、AuditDegraded 不变），待写队列里那条才是 AuditUnavailable / 降级标记。
    /// </summary>
    private static string AuditCase38b()
    {
            var root = Path.Combine(Path.GetTempPath(), "prt-selftest-audit-" + Guid.NewGuid().ToString("N"));
            var manual = new ManualClock(new DateTimeOffset(2026, 9, 24, 10, 0, 0, TimeSpan.FromHours(8)));
            try
            {
                Fixture(SafeRuntime.File.CreateDirectory(root, "创建自检临时目录"));
                var blocker = Path.Combine(root, "blocker");
                Fixture(SafeRuntime.File.WriteText(blocker, "x", "造一个以文件充当目录分量的落点"));
                var dir = Path.Combine(blocker, "audit");

                using var store = new AuditStore(AuditFailurePolicy.Buffer, manual, () => "selftest", dir);
                store.Initialize();

                var original = new AuditRecord(
                    "selftest", "FS-01", "C:/selftest.txt", AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
                    detail: "degraded-copy", time: manual.Now());

                var outcome = store.TryAppend(original);
                if (outcome != AuditWriteOutcome.Buffered)
                {
                    throw new InvalidOperationException($"写入失败时期望 Buffered（Buffer 策略），实际 {outcome}");
                }

                // 这三条就是缺陷 B 的判据：原件不得被改写。
                if (original.Code != PssCode.Ok)
                {
                    throw new InvalidOperationException(
                        $"调用方记录的 Code 被改写成 {original.Code}（应为 Ok）——降级不是副本而是别名");
                }
                if (original.AuditDegraded)
                {
                    throw new InvalidOperationException("调用方记录被标成 AuditDegraded——降级不是副本而是别名");
                }
                if (store.PendingCount != 1)
                {
                    throw new InvalidOperationException($"待写条数应为 1，实际 {store.PendingCount}");
                }

                return "降级写入返回 Buffered；原件 Code=Ok、AuditDegraded=false 未被改写";
            }
            finally
            {
                try
                {
                    Fixture(SafeRuntime.File.DeleteDirectory(root, recursive: true, reason: "清理自检临时目录"));
                }
                catch
                {
                    // 清理失败不影响结论。
                }
            }
    }

    /// <summary>
    /// 释放一次传入的审计存储（供幂等性自检调用两次）。
    /// <para>
    /// 参数化是刻意的：本方法**不获取**该对象，只是替调用方释放它——"手动 Dispose 未包 finally"
    /// 这条判据针对的是"同方法内自己 new 出来又没用 using 兜住"的资源，注入 / 别处所有的对象不在此列。
    /// </para>
    /// </summary>
    private static void ReleaseOnce(IDisposable store) => store.Dispose();
}
