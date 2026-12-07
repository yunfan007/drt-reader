using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块二（IM）：拦截层（4.5，规范性）。
/// 程序内未被申报（Ask）直接发生的敏感行为，由本层兜底：未申报一律 Deny（2.1 默认拒绝）。
/// - 命中误报白名单（6.1.5）→ 放行（仍写审计）；
/// - 命中有效许可（2.3：不得对已 allow 且在有效期内的行为重复阻断）→ 放行；
/// - 其余 → Deny + 写 Undeclared 审计（拦截层兜底裁决本身不是申报，不产生许可）。
/// </summary>
public sealed class InterceptClient : IDisposable
{
    private static readonly object s_gate = new();
    private static InterceptClient? s_current;

    private readonly InterceptOptions _options;
    private readonly SafetyProcessState _runtime;
    private readonly WhitelistStore _whitelist;
    private bool _disposed;

    private InterceptClient(InterceptOptions options, SafetyProcessState runtime, WhitelistStore whitelist)
    {
        _options = options;
        _runtime = runtime;
        _whitelist = whitelist;
    }

    /// <summary>本进程已注册的拦截层；未注册为 null。</summary>
    public static InterceptClient? Current
    {
        get
        {
            lock (s_gate)
            {
                return s_current is { _disposed: false } ? s_current : null;
            }
        }
    }

    /// <summary>注册拦截层（每进程一次；重复注册返回同一实例）。</summary>
    public static InterceptClient Register(InterceptOptions? options = null)
    {
        lock (s_gate)
        {
            if (s_current is { _disposed: false })
            {
                return s_current;
            }
            var opts = options ?? new InterceptOptions();
            // 与 SafetyClient.Create 同一入口：Acquire 记一份持有，注销时归还（D-12）。
            var runtime = SafetyEnvironment.Acquire();
            var whitelist = new WhitelistStore(runtime.ProgramId);
            s_current = new InterceptClient(opts, runtime, whitelist);
            return s_current;
        }
    }

    /// <summary>拦截层是否在位（程序可用此判断自检口径）。</summary>
    public bool IsActive => !_disposed;

    /// <summary>误报白名单（模块管理界面展示 / 增删用）。</summary>
    public WhitelistStore Whitelist => _disposed ? throw new ObjectDisposedException(nameof(InterceptClient)) : _whitelist;

    /// <summary>
    /// 拦截层裁决（4.5 Report）：拦截点在行为发生处调用；结果只读，不产生许可。
    /// 签名与 4.5 一致：<c>Report(string action, string target, string? stackSummary = null)</c>；
    /// 只抛 ArgumentNullException（编程错误，4.10 第 1 条），业务结果走返回值。
    /// 许可与白名单的匹配按 4.7.1 的规范化规则判定（精确匹配口径），<paramref name="stackSummary"/> 仅用于留痕。
    /// </summary>
    public InterceptReport Report(string action, string target, string? stackSummary = null)
    {
        var matchMode = MatchMode.Exact;
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(target);
        if (_disposed)
        {
            return new InterceptReport(DecisionStatus.Deny, PssCode.NoModule, "拦截层已注销，按拒绝处理");
        }

        // 用本实例持有的那一份运行时，而不是 SafetyEnvironment.Runtime：
        // 后者是"无主借用"，会把运行时钉到显式 Shutdown；本类已在 Register 时记了一份持有，
        // 归还点明确（Dispose），没有必要再去钉一次。
        var runtime = _runtime;

        // ① 行为编号必须落在 3.6 目录内（未知行为视为未申报）。
        var item = BehaviorCatalog.Find(action);
        if (item is null)
        {
            Audit(runtime, action, target, AuditDecision.Undeclared, PssCode.BadArg,
                $"拦截到目录外行为编号：{action}", requestId: null, cached: false);
            return new InterceptReport(DecisionStatus.Deny, PssCode.BadArg, $"行为编号不存在（3.6 目录 63 项）：{action}");
        }

        // ② 误报白名单（6.1.5）：命中放行，仍写审计。
        if (_whitelist.IsWhitelisted(target))
        {
            Audit(runtime, action, target, AuditDecision.Allow, PssCode.Ok,
                "拦截层命中误报白名单，放行", requestId: null, cached: true);
            return new InterceptReport(DecisionStatus.Allow, PssCode.Ok, "命中误报白名单，放行");
        }

        // ③ 有效许可（2.3）：放行且不重复扣减——扣减只发生在申报路径（6.1.3 模块权威计数）。
        if (runtime.Permits.TryGetActivePermit(
                action, Matching.Normalize(target), matchMode,
                runtime.Now, out var rid, out var _))
        {
            Audit(runtime, action, target, AuditDecision.Allow, PssCode.Ok,
                $"拦截层命中有效许可（{rid}），放行", requestId: rid, cached: true);
            return new InterceptReport(DecisionStatus.Allow, PssCode.Ok, "命中已授予许可，放行");
        }

        // ④ 未申报：默认拒绝（2.1），写 undeclared 审计。
        // 栈摘要只记"是否提供"，不落内容（2.1 最小采集 / 12.2 单条大小）。
        var stackNote = string.IsNullOrWhiteSpace(stackSummary) ? string.Empty : "，附调用点摘要";
        Audit(runtime, action, target, AuditDecision.Undeclared, PssCode.Denied,
            $"拦截到未申报行为（{item.Category}，{item.Title}），按默认拒绝处理{stackNote}", requestId: null, cached: false);
        return new InterceptReport(DecisionStatus.Deny, PssCode.Denied, "行为未申报，按默认拒绝处理（先经 Ask 申报）");
    }

    /// <summary>
    /// 注销拦截层：摘掉本进程的注册并归还一份运行时持有。
    /// <para>与模块一同样不撤销许可、不删除审计、不丢弃待写队列（4.10 第 5 条）。</para>
    /// </summary>
    public void Dispose()
    {
        var already = false;
        lock (s_gate)
        {
            already = _disposed;
            _disposed = true;
            if (ReferenceEquals(s_current, this))
            {
                s_current = null;
            }
        }
        if (already)
        {
            return;
        }
        SafetyEnvironment.Release(_runtime);
    }

    // ───────────────────────────── 内部 ─────────────────────────────

    /// <summary>写一条拦截层审计；策略（Deny/Buffer/Escalate）由审计存储内部处置（2.6.1）。</summary>
    private static void Audit(SafetyProcessState runtime, string action, string target,
                              AuditDecision decision, PssCode code, string detail,
                              string? requestId, bool cached)
    {
        var audit = runtime.Audit;
        audit?.TryAppend(new AuditRecord(
            runtime.ProgramId, action, Matching.Normalize(target),
            decision, code, AuditLayer.Intercept,
            detail: detail, requestId: requestId, cached: cached));
    }
}
