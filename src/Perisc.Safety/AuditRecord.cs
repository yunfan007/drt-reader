using System;

namespace Perisc.Safety;

/// <summary>一条审计记录（4.7 / 7.4）：detail 单行，不得含输入内容或剪贴板正文。</summary>
public sealed class AuditRecord
{
    public AuditRecord(string program, string action, string target,
                       AuditDecision decision, PssCode code, AuditLayer layer, string detail,
                       string? requestId = null, bool cached = false, TimeSpan? duration = null,
                       string? evidence = null, DateTimeOffset? time = null,
                       bool auditDegraded = false, DateTimeOffset? backfilledAt = null,
                       bool trustedMode = false, PrivilegeLevel? privilegeLevel = null)
    {
        Program = program ?? throw new ArgumentNullException(nameof(program));
        Action = action ?? throw new ArgumentNullException(nameof(action));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        Decision = decision;
        Code = code;
        Layer = layer;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
        RequestId = requestId;
        Cached = cached;
        Duration = duration;
        Evidence = evidence;
        // 未给时刻时取进程时钟，而不是 DateTimeOffset.Now：4.7 规定的构造签名不能加时钟参数，
        // 经 SafetyEnvironment.Clock 取值可让"默认时刻"同样受 6.1.3 的回拨保护。
        Time = time ?? SafetyEnvironment.Clock.Now();
        AuditDegraded = auditDegraded;
        BackfilledAt = backfilledAt;
        TrustedMode = trustedMode;
        PrivilegeLevel = privilegeLevel;
    }

    public DateTimeOffset Time { get; internal set; }
    public string Program { get; internal set; }
    public string Action { get; internal set; }
    public string Target { get; internal set; }
    public AuditDecision Decision { get; internal set; }
    public PssCode Code { get; internal set; }
    public AuditLayer Layer { get; internal set; }
    public string Detail { get; internal set; }
    public string? RequestId { get; internal set; }
    public bool Cached { get; internal set; }
    public TimeSpan? Duration { get; internal set; }

    /// <summary>仅 Escalation 必需（sha256:&lt;64hex&gt;，6.2.3）。</summary>
    public string? Evidence { get; internal set; }

    /// <summary>2.6.1：本条是否在审计降级状态下写入。</summary>
    public bool AuditDegraded { get; internal set; }

    /// <summary>补写时刻；仅补写产生的记录有值（4.4）。</summary>
    public DateTimeOffset? BackfilledAt { get; internal set; }

    /// <summary>4.7.2：本条裁决是否因受信任模式而免除弹窗。默认 false。</summary>
    public bool TrustedMode { get; internal set; }

    /// <summary>4.8.1：本条发生时的特权等级；非特权相关记录可为空，根范围访问记录必须有值。</summary>
    public PrivilegeLevel? PrivilegeLevel { get; internal set; }

    /// <summary>
    /// 按一次裁决快速构造"已执行"记录（6.1.7）。
    /// <para>
    /// 本方法是公开的便捷构造器，签名里不能出现 internal 的运行时类型，
    /// 故经 <see cref="SafetyEnvironment"/> 取进程运行时——那里只暴露"复用既有实例"，
    /// 不接受外部替换，与改造前"任意位置可改的静态属性"不是一回事。
    /// </para>
    /// </summary>
    public static AuditRecord For(Decision decision, string detail)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var runtime = SafetyEnvironment.Runtime;
        var (action, target) = runtime.LookupLastRequest(decision.RequestId);
        var audit = decision.Status switch
        {
            DecisionStatus.Allow => AuditDecision.Allow,
            DecisionStatus.Deny => AuditDecision.Deny,
            _ => AuditDecision.Ask,
        };
        return new AuditRecord(
            program: runtime.ProgramId,
            action: action,
            target: target,
            decision: audit,
            code: decision.Code,
            layer: AuditLayer.Arm,
            detail: detail ?? throw new ArgumentNullException(nameof(detail)),
            requestId: decision.RequestId,
            time: SafetyEnvironment.Clock.Now());
    }
}


