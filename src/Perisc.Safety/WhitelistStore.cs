using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 误报白名单存储（6.1.5，规范性）：
/// - 条目 Rule = "&lt;匹配模式&gt; &lt;对象文本&gt;"，上限 64 条；
/// - 持久化于 &lt;程序目录&gt;\安全\白名单\whitelist-&lt;程序标识&gt;.json（见 <see cref="SafetyPaths"/>）；
/// - 命中白名单的未申报事件放行（不升级、不终止），但仍然写审计。
/// </summary>
public sealed class WhitelistStore
{
    private const int MaxEntries = 64; // 12.2

    /// <summary>状态锁：只保护 <see cref="_entries"/>（纯内存）。</summary>
    private readonly object _gate = new();

    /// <summary>
    /// I/O 闸门：独占白名单文件的读与写。
    /// <para>
    /// 与状态锁分开的理由是 D-28：原先 <c>Save()</c> 在 <c>_gate</c> 内做整文件重写，
    /// 于是磁盘一慢，连只读的 <see cref="Snapshot"/> 与 <see cref="IsWhitelisted"/> 都要排队。
    /// 现在读方法只取 <c>_gate</c>，完全不碰磁盘。
    /// </para>
    /// <para>
    /// 读-改-写整段仍由 <c>_io</c> 独占——这是必要的：白名单是"整表重写"语义，
    /// 两条并发的增删若各自读旧表再写，后写的那次会把先写的条目抹掉。
    /// </para>
    /// <para>锁序铁律：**先 <c>_io</c>、后 <c>_gate</c>，绝不反向**（与 AuditStore 同一约定）。</para>
    /// <para>
    /// 本类不实现 <c>IDisposable</c>、也不释放 <c>_io</c>：<c>SemaphoreSlim</c> 是纯托管对象
    /// （未访问 <c>AvailableWaitHandle</c> 时不申请非托管句柄），不释放不是泄漏（D-11c 明文）；
    /// 而释放它会引入新的失败模式——已通过闸门、正要 <c>Release()</c> 的线程会拿到
    /// <c>ObjectDisposedException</c>。这条规则全仓一致，登记在《设计取舍》。
    /// </para>
    /// </summary>
    private readonly SemaphoreSlim _io = new(1, 1);

    private readonly List<WhitelistEntry> _entries = new();
    private readonly string _filePath;

    public WhitelistStore(string programId)
    {
        _filePath = SafetyPaths.WhitelistPath(Sanitize(programId));
        Load();
    }

    public string FilePath => _filePath;

    /// <summary>当前条目快照。</summary>
    public IReadOnlyList<WhitelistEntry> Snapshot()
    {
        lock (_gate)
        {
            return new List<WhitelistEntry>(_entries);
        }
    }

    /// <summary>新增条目；规则非法或超上限返回 BadArg / Limit，成功返回 Ok。</summary>
    public PssResult TryAdd(WhitelistEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var error = ValidateRule(entry.Rule);
        if (error is not null)
        {
            return new PssResult(PssCode.BadArg, error);
        }

        _io.Wait();
        try
        {
            List<WhitelistEntry>? snapshot = null;
            lock (_gate)
            {
                if (_entries.Count >= MaxEntries)
                {
                    return new PssResult(PssCode.Limit, $"白名单条目已达上限（{MaxEntries}）");
                }
                foreach (var existing in _entries)
                {
                    if (string.Equals(existing.Rule, entry.Rule, StringComparison.Ordinal))
                    {
                        // 6.1.5：条目按 Rule 全文相等去重；重复申报是幂等 no-op，不判 BadArg。
                        return new PssResult(PssCode.Ok, "no-op：已存在相同规则");
                    }
                }
                _entries.Add(entry);
                // 在状态锁内取快照，落盘用快照：**不**把 _entries 带出锁去序列化，
                // 否则序列化期间发生的增删会让写出的文件与内存状态不一致。
                snapshot = new List<WhitelistEntry>(_entries);
            }

            Save(snapshot);
            return new PssResult(PssCode.Ok, "白名单条目已添加");
        }
        finally
        {
            _io.Release();
        }
    }

    /// <summary>按规则文本移除条目（幂等）。</summary>
    public PssResult Remove(string rule)
    {
        if (string.IsNullOrWhiteSpace(rule))
        {
            return new PssResult(PssCode.BadArg, "规则文本不能为空白");
        }

        _io.Wait();
        try
        {
            List<WhitelistEntry>? snapshot = null;
            lock (_gate)
            {
                var removed = _entries.RemoveAll(e => string.Equals(e.Rule, rule, StringComparison.Ordinal));
                if (removed > 0)
                {
                    snapshot = new List<WhitelistEntry>(_entries);
                }
            }
            if (snapshot is not null)
            {
                Save(snapshot);
            }
        }
        finally
        {
            _io.Release();
        }
        return new PssResult(PssCode.Ok, "no-op");
    }

    /// <summary>目标文本是否命中任一白名单规则（6.1.5：匹配语义与许可一致）。</summary>
    public bool IsWhitelisted(string target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return false;
        }
        lock (_gate)
        {
            foreach (var entry in _entries)
            {
                if (TryParseRule(entry.Rule, out var mode, out var ruleTarget) &&
                    Matching.IsMatch(ruleTarget, mode, target))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // ───────────────────────────── 规则解析 ─────────────────────────────

    /// <summary>
    /// 解析 "&lt;匹配模式&gt; &lt;对象文本&gt;"（6.1.5）：匹配模式的拼写**按 5.2 第 ⑥ 条**取
    /// <c>exact / pathPrefix / hostSuffix / hostPortRange</c>（C# 枚举名不得直接上线，P.4 会逐字比对）；非法返回 false。
    /// </summary>
    private static bool TryParseRule(string rule, out MatchMode mode, out string target)
    {
        mode = MatchMode.Exact;
        target = string.Empty;
        var firstSpace = rule.IndexOf(' ', StringComparison.Ordinal);
        if (firstSpace <= 0)
        {
            return false;
        }
        if (!PssText.TryParseMatchMode(rule[..firstSpace], out mode))
        {
            return false;
        }
        target = rule[(firstSpace + 1)..].Trim();
        return target.Length > 0 && target.Length <= 1024;
    }

    /// <summary>新增前的规则校验（6.1.5：语法与许可对象同规格）。</summary>
    private static string? ValidateRule(string rule)
    {
        if (string.IsNullOrWhiteSpace(rule))
        {
            return "规则文本为空白";
        }
        if (rule.Length > 1100)
        {
            return "规则文本超过长度上限";
        }
        if (!TryParseRule(rule, out _, out _))
        {
            return "规则必须为「<匹配模式> <对象文本>」，匹配模式为 exact / pathPrefix / hostSuffix / hostPortRange（6.1.5）";
        }
        return null;
    }

    // ───────────────────────────── 持久化 ─────────────────────────────

    private void Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return;
            }
            using var doc = JsonDocument.Parse(File.ReadAllText(_filePath, Encoding.UTF8));
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                string rule = element.TryGetProperty("rule", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : string.Empty;
                string reason = element.TryGetProperty("reason", out var rs) && rs.ValueKind == JsonValueKind.String ? rs.GetString()! : string.Empty;
                string evidence = element.TryGetProperty("evidence", out var ev) && ev.ValueKind == JsonValueKind.String ? ev.GetString()! : string.Empty;
                if (rule.Length > 0)
                {
                    _entries.Add(new WhitelistEntry(rule, reason, evidence));
                }
            }
        }
        catch
        {
            // 文件损坏视为无白名单（fail-closed：不会因此放行任何未申报行为）。
            _entries.Clear();
        }
    }

    /// <summary>
    /// 把一份条目快照整表写入白名单文件（**调用方须已持 <c>_io</c>**）。
    /// 参数是快照而非直接读 <c>_entries</c>：落盘内容必须与调用方在状态锁内看到的那一份一致。
    /// </summary>
    private void Save(IReadOnlyList<WhitelistEntry> entries)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var sb = new StringBuilder("[");
            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }
                sb.Append("{\"rule\":").Append(JsonSerializer.Serialize(entries[i].Rule));
                sb.Append(",\"reason\":").Append(JsonSerializer.Serialize(entries[i].Reason));
                sb.Append(",\"evidence\":").Append(JsonSerializer.Serialize(entries[i].Evidence));
                sb.Append('}');
            }
            sb.Append(']');
            File.WriteAllText(_filePath, sb.ToString(), new UTF8Encoding(false));
        }
        catch
        {
            SafetyDiagnostics.ReportGuardChannelFailure("WhitelistStore.Persist");
            // 吞掉的是"白名单落盘失败"（权限 / 磁盘满）；降级到"内存条目仍生效，下次修改时重试"。
            // 方向是安全的：内存里的白名单才是裁决依据，落盘只影响重启后是否还记得。
            // 何时应传播：不需要——4.10 第 1 条要求以返回值表达结果；且放行判定不得因写盘失败而中断。
        }
    }

    private static string Sanitize(string programId)
    {
        var sb = new StringBuilder(programId.Length);
        foreach (var ch in programId)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '.' ? ch : '_');
        }
        var text = sb.ToString();
        return text.Length > 64 ? text[..64] : text;
    }
}
