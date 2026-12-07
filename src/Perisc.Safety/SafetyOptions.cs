using System;

namespace Perisc.Safety;

/// <summary>SafetyClient 配置（4.7）：默认超时 5 秒、审计失败策略 Buffer、申报频率 10 次/秒。</summary>
public sealed class SafetyOptions
{
    public SafetyOptions(TimeSpan? askTimeout = null,
                         bool blockOnModuleUnavailable = true,
                         bool autoRecordDecisions = true,
                         AuditFailurePolicy auditFailurePolicy = AuditFailurePolicy.Buffer,
                         IntegrationMode mode = IntegrationMode.Native,
                         string? programId = null,
                         SafetyUiHost? uiHost = null,
                         int askRateLimitPerSecond = DefaultAskRateLimitPerSecond)
    {
        AskTimeout = askTimeout;
        BlockOnModuleUnavailable = blockOnModuleUnavailable;
        AutoRecordDecisions = autoRecordDecisions;
        AuditFailurePolicy = auditFailurePolicy;
        Mode = mode;
        ProgramId = programId;
        UiHost = uiHost;
        AskRateLimitPerSecond = askRateLimitPerSecond;
    }

    /// <summary>2.1 的申报频率默认值：10 次/秒。</summary>
    public const int DefaultAskRateLimitPerSecond = 10;

    /// <summary>2.1 的申报频率硬上限：100 次/秒。超过此值的声明只按此值生效。</summary>
    public const int MaxAskRateLimitPerSecond = 100;

    /// <summary>默认 5 秒（4.3 第 3 条）。</summary>
    public TimeSpan? AskTimeout { get; internal set; }

    /// <summary>2.6：模块不可用时是否 fail-closed（默认是）。</summary>
    public bool BlockOnModuleUnavailable { get; internal set; }

    /// <summary>是否自动为每个裁决写审计（默认是）。</summary>
    public bool AutoRecordDecisions { get; internal set; }

    /// <summary>审计写入失败时的策略（2.6.1）；默认 Buffer。</summary>
    public AuditFailurePolicy AuditFailurePolicy { get; internal set; }

    /// <summary>接入模式（2.7）；须与行为清单一致。</summary>
    public IntegrationMode Mode { get; internal set; }

    /// <summary>本程序标识（审计与安全中心展示用；Create 时登记到运行时）。</summary>
    public string? ProgramId { get; internal set; }

    /// <summary>
    /// 本程序声明的申报频率上限（次/秒，2.1）：默认 <see cref="DefaultAskRateLimitPerSecond"/>（10），
    /// 硬上限 <see cref="MaxAskRateLimitPerSecond"/>（100）；超出硬上限的取值按硬上限生效。
    /// <para>
    /// 为什么这个值可声明：2.1 给出的形式是「默认值 + 硬上限」——默认值是正常使用下的合理选择，
    /// 硬上限是"不得超过"的边界。原实现把它写死成默认值，等于取消了"可以声明得更高"这一半。
    /// </para>
    /// <para>
    /// 超限时申报得到的是 <c>PssCode.Limit</c>（<b>不是</b>安全裁决），处置办法由 2.1 给出：
    /// <b>降频</b>、合并申报，或减少同时持有的许可。本库<b>不</b>代为退让重报——
    /// 那会把同步 API 变成会阻塞调用线程的 API（详见 <c>SafeExecutor</c> 的类注释）。
    /// 因此需要高节拍的场景（自检框架以机器速度扮演用户）应<b>显式声明</b>本值，
    /// 而一般的界面程序保持默认 10 次/秒即可：它的申报节拍由用户逐条答复决定，本来到不了上限。
    /// </para>
    /// </summary>
    public int AskRateLimitPerSecond { get; internal set; }

    /// <summary>本程序随包声明的特权等级（4.8.1）：None / Restricted / ReadRoot / FullSystem，
    /// 运行时只读；宿主在创建客户端时按发布物清单指定。</summary>
    public PrivilegeLevel PrivilegeLevel { get; internal set; } = PrivilegeLevel.None;

    /// <summary>
    /// 界面挂钩（3.4 ask / ShowUi）。未提供时申报一律按"用户未决定"拒绝（fail-closed），
    /// <c>ShowUiAsync</c> 返回 NoModule。
    /// <para>
    /// **按客户端实例持有**：不再有进程级静态挂钩（9.6.4 / D-07）。
    /// 同一进程里两个 <see cref="SafetyClient"/> 可以各有各的界面宿主，
    /// 这在原先的 <c>public static</c> handler 下无法表达。
    /// </para>
    /// </summary>
    public SafetyUiHost? UiHost { get; internal set; }
}
