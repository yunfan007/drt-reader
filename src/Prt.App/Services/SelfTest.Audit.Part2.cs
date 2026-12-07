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
