using System.Globalization;
using System.Threading;

namespace Perisc.Safety;

/// <summary>
/// 安全设施自身的失败计数：审计通道、守护通道、配置迁移。
/// <para>
/// <b>为什么需要它</b>：这几条路径上的 <c>catch</c> 大多数**应该**吞掉异常——通道坏了不该让裁决跟着失败，
/// 启动期读不到历史文件也不该阻止程序打开。问题不在"吞"，而在"吞完没有任何出口"：
/// 出过多少次失败、最近一次落在哪个站点，全都只写在注释里，事后再怎么翻日志也看不出来。
/// 本类型就是那个出口：只增不减的内存计数 + 最近站点，供界面与安全中心展示与导出。
/// </para>
/// <para>
/// <b>边界</b>：这里**不**做磁盘 I/O、不写日志、不抛异常。计数是"过程性事实"，
/// 真正的审计事实仍由 <see cref="AuditStore"/> 写入（"审计写不进去"这件事在恢复后由
/// <c>audit-degradation-summary</c> 元记录落进审计日志）。两处分工：这里保证"此刻可见"，
/// 审计保证"事后可查"。
/// </para>
/// <para>
/// <b>线程安全</b>：全部经 <see cref="Interlocked"/> / <see cref="Volatile"/>，可被任意线程调用，
/// 不需要也不允许调用方持锁（持锁调用会与锁序铁律冲突）。
/// </para>
/// </summary>
public static class SafetyDiagnostics
{
    private static long _auditChannelFailures;
    private static long _guardChannelFailures;
    private static long _configMigrationFailures;
    private static string _lastAuditSite = string.Empty;
    private static string _lastGuardSite = string.Empty;

    /// <summary>审计通道失败次数（写入 / 校验 / 待写日志 / 升级记录）。</summary>
    public static long AuditChannelFailures => Interlocked.Read(ref _auditChannelFailures);

    /// <summary>守护通道失败次数（帧收发、心跳、会话）。</summary>
    public static long GuardChannelFailures => Interlocked.Read(ref _guardChannelFailures);

    /// <summary>配置迁移失败次数（历史配置搬家）。</summary>
    public static long ConfigMigrationFailures => Interlocked.Read(ref _configMigrationFailures);

    /// <summary>最近一次审计通道失败的站点（文件名或方法名），供定位。</summary>
    public static string LastAuditSite => Volatile.Read(ref _lastAuditSite);

    /// <summary>最近一次守护通道失败的站点。</summary>
    public static string LastGuardSite => Volatile.Read(ref _lastGuardSite);

    /// <summary>记一次审计通道失败。<paramref name="site"/> 一律传出路位置（<c>nameof(...)</c> 或文件名）。</summary>
    public static void ReportAuditChannelFailure(string site)
    {
        Interlocked.Increment(ref _auditChannelFailures);
        Volatile.Write(ref _lastAuditSite, site ?? string.Empty);
    }

    /// <summary>记一次守护通道失败。</summary>
    public static void ReportGuardChannelFailure(string site)
    {
        Interlocked.Increment(ref _guardChannelFailures);
        Volatile.Write(ref _lastGuardSite, site ?? string.Empty);
    }

    /// <summary>记一次配置迁移失败。</summary>
    public static void ReportConfigMigrationFailure(string site)
    {
        Interlocked.Increment(ref _configMigrationFailures);
    }

    /// <summary>
    /// 一行摘要（无失败时为空串）。用于状态栏、安全中心与自检报告——
    /// 不返回"一切正常"，因为"没有失败"与"没有检查"在界面上必须是两句话。
    /// </summary>
    public static string Summary
    {
        get
        {
            var audit = AuditChannelFailures;
            var guard = GuardChannelFailures;
            var migration = ConfigMigrationFailures;
            if (audit == 0 && guard == 0 && migration == 0)
            {
                return string.Empty;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "安全设施失败计数：审计通道 {0} 次（最近 {1}）、守护通道 {2} 次（最近 {3}）、配置迁移 {4} 次",
                audit,
                string.IsNullOrEmpty(LastAuditSite) ? "—" : LastAuditSite,
                guard,
                string.IsNullOrEmpty(LastGuardSite) ? "—" : LastGuardSite,
                migration);
        }
    }
}
