using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Perisc.Safety;

/// <summary>
/// 进程内共享运行时（实现内部）：程序标识、许可存储、审计存储、频控与状态归集。
/// 模块一（SafetyClient）与模块二（InterceptClient）共用同一实例，保证许可缓存
/// 与审计在两层之间一致（2.3：不得对已获 allow 且在有效期内的行为重复阻断）。
/// <para>
/// <b>释放契约（9.6.4 / D-12）</b>：本类是审计存储的持有者，而审计存储持有补写定时器。
/// 定时器会经定时器队列把自身挂成 GC 根，不 Dispose 就是真实泄漏（不是"等 GC 回收"那类）。
/// 因此本类实现 <see cref="IDisposable"/>，由 <see cref="SafetyEnvironment"/> 在
/// 最后一份持有归还、或宿主显式关闭环境时调用。
/// </para>
/// </summary>
internal sealed class SafetyProcessState : IDisposable
{
    private readonly object _gate = new();
    private int _askTimestampsCount;
    private readonly long[] _askTicks = new long[128]; // 环形记录近 128 次申报时刻（按 2.1 硬上限 100 次/秒取容量）
    private int _askIndex;

    /// <summary><see cref="TryReserveAskSlot"/> 的窗口上限，由客户端按 2.1 声明（默认 10 次/秒）。</summary>
    private int _askRateLimitPerSecond = SafetyOptions.DefaultAskRateLimitPerSecond;

    private bool _guardUnavailable;
    private bool _disposed;

    // 审计降级已升级（2.6.1 Escalate）：用无锁字段承接审计存储的回调，避免与审计存储的锁形成环。
    private volatile bool _auditEscalated;

    /// <summary>
    /// 运行时的唯一构造入口由 <see cref="SafetyEnvironment"/> 把持：不再有可被任意改写的静态属性，
    /// 进程内共享同一实例的要求（2.3）由环境持有者保证，而不是靠"到处都是的静态字段"保证。
    /// </summary>
    internal SafetyProcessState(ISafetyClock clock)
    {
        Clock = clock;
        Permits = new PermitStore(() => clock.Now());
    }

    /// <summary>注入的时钟；运行时内**不得**再直接读系统时间。</summary>
    internal ISafetyClock Clock { get; }

    public string ProgramId { get; private set; } = "unknown-program";
    public PermitStore Permits { get; }
    public AuditStore? Audit { get; private set; }
    public AuditFailurePolicy AuditPolicy { get; private set; } = AuditFailurePolicy.Buffer;

    /// <summary>受信任模式状态（4.7）：模块一持有的、按程序记录的布尔状态，初始 Off，程序侧只读。</summary>
    public TrustState TrustState { get; internal set; } = TrustState.Off;

    /// <summary>登记程序标识（首次生效；guard.connect 或首次 Create 时调用）。</summary>
    public void RegisterProgram(string programId)
    {
        if (string.IsNullOrWhiteSpace(programId))
        {
            return;
        }
        lock (_gate)
        {
            if (ProgramId == "unknown-program")
            {
                ProgramId = programId.Trim();
            }
        }
    }

    /// <summary>
    /// 初始化审计存储（按首次 SafetyOptions 的策略）；重复调用忽略。
    /// </summary>
    /// <param name="policy">审计写入失败时的策略（2.6.1）。</param>
    /// <param name="directory">
    /// 落点覆盖；null 表示用 <see cref="AuditStore"/> 的标准路径。
    /// 由 <see cref="SafetyEnvironment.AuditDirectory"/> 传入——只有在隔离环境里才非空，
    /// 目的与 <see cref="AuditStore"/> 的同名构造参数一致：自检不得写到用户的真实审计数据上。
    /// </param>
    public void EnsureAudit(AuditFailurePolicy policy, string? directory = null)
    {
        AuditStore? created = null;
        lock (_gate)
        {
            if (_disposed)
            {
                // 已拆除的环境不再建立新的审计存储：否则会起一个没人负责停的补写定时器。
                return;
            }
            if (Audit is null)
            {
                // 构造只建字段。目录创建、完整性校验、接管遗留待写文件都要读盘，
                // 一律推到锁外（AuditStore.Initialize）——这是 D-28 在本类上的全部修复点。
                created = new AuditStore(policy, Clock, () => ProgramId, directory);
                Audit = created;
            }
            AuditPolicy = policy;
        }

        if (created is not null)
        {
            // 2.6.1 Escalate：同一会话内第二次降级升级为 Escalation —— 状态随即降级（6.1.4）。
            created.Escalated += _ => _auditEscalated = true;
            created.Initialize();
        }
    }

    /// <summary>守护连接状态标记（6.1.4：Degraded 条件之一）。</summary>
    public void SetGuardUnavailable(bool unavailable)
    {
        lock (_gate)
        {
            _guardUnavailable = unavailable;
        }
    }

    /// <summary>当前模块状态（6.1.4）：Unavailable 仅在库自身不可用时出现（本实现编译期内建，不会出现）。</summary>
    public ModuleState State
    {
        get
        {
            var audit = Audit;
            if (audit is not null && audit.HasPendingBacklog)
            {
                return ModuleState.Degraded;
            }
            if (_auditEscalated)
            {
                return ModuleState.Degraded;
            }
            lock (_gate)
            {
                if (_guardUnavailable)
                {
                    return ModuleState.Degraded;
                }
            }
            return ModuleState.Ready;
        }
    }

    /// <summary>申报频控（2.1：默认 10 次/秒，硬上限 100 次/秒）。超限返回 false。</summary>
    public bool TryReserveAskSlot()
    {
        lock (_gate)
        {
            // 用注入的时钟，而不是 Environment.TickCount64：限流窗口需要一个**单调**的时刻源，
            // 而注入时钟按契约保证单调（MonotonicClock），同时让自检能在一个进程内验证限流。
            var now = Clock.Now().ToUnixTimeMilliseconds();
            var windowStart = now - 1000;
            var count = 0;
            for (var i = 0; i < _askTicks.Length; i++)
            {
                if (_askTicks[i] >= windowStart)
                {
                    count++;
                }
            }
            if (count >= _askRateLimitPerSecond)
            {
                return false;
            }
            _askTicks[_askIndex % _askTicks.Length] = now;
            _askIndex++;
            _askTimestampsCount++;
            return true;
        }
    }

    /// <summary>
    /// 声明本进程的申报频率上限（2.1：默认 10 次/秒、硬上限 100 次/秒）。
    /// <para>
    /// 取<b>已声明值中的最大值</b>，并一律按 2.1 的硬上限截断（100）。
    /// 为什么取最大而不是取最小：这个值表达的是"本程序声称自己确实会用到多大节拍"，
    /// 而运行时为进程级共享（2.3）——一个客户端声明得高，说明这个程序确实有高节拍的路径；
    /// 按最小生效会让后建的保守客户端把先前声明的高节拍场景按回默认值，
    /// 于是"声明了却仍然被限流"，比不声明更糟（声明与实际不符）。
    /// 在正常的本程序里只有一个客户端（界面路径）或一个自检客户端，两者不会并存。
    /// </para>
    /// </summary>
    public void DeclareAskRateLimit(int perSecond)
    {
        var declared = Math.Clamp(perSecond, 1, SafetyOptions.MaxAskRateLimitPerSecond);
        lock (_gate)
        {
            if (declared > _askRateLimitPerSecond)
            {
                _askRateLimitPerSecond = declared;
            }
        }
    }

    /// <summary>
    /// 取当前时刻。6.1.3 的"回拨不得延长许可"由注入的时钟承担（见 <see cref="MonotonicClock"/>）。
    /// <para>
    /// 改造前这里自己读系统时间并维护观察最大值——那样只有本运行时被保护，
    /// 而审计分片命名、守护心跳等位置仍各读各的时钟，保护并不完整。
    /// </para>
    /// </summary>
    public DateTimeOffset Now() => Clock.Now();

    /// <summary>记录 requestId 与 (Action, Target) 的关联（6.1.7 AuditRecord.For 回填用）。</summary>
    public void RememberRequest(string requestId, string action, string target)
        => Permits.RememberRequest(requestId, action, target);

    /// <summary>查某次申报的行为与对象（无关联返回空串）。</summary>
    public (string Action, string Target) LookupLastRequest(string requestId)
        => Permits.LookupRequest(requestId);

    /// <summary>
    /// 拆除运行时：放下审计存储（含补写定时器）。
    /// <para>
    /// 幂等；可在任意线程调用。**不撤销许可**（4.10 第 5 条：Dispose 不得撤销已有许可），
    /// 也不删除审计、不丢弃待写队列——那三件事与"释放资源"是两回事，
    /// 只有 <c>RevokeAll</c> / <c>Purge</c> 这类显式接口才做。
    /// </para>
    /// <para>
    /// 审计存储的 <c>Dispose</c> 在锁**外**调用：它要等在途的补写循环退出（有上限），
    /// 持 <c>_gate</c> 干等会把状态查询整条堵住——正是本改造要消除的形态。
    /// </para>
    /// </summary>
    public void Dispose()
    {
        AuditStore? audit;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            audit = Audit;
            Audit = null;
        }
        audit?.Dispose();
    }
}



