using System;

namespace Perisc.Safety;

/// <summary>
/// 时钟（**实现级扩展**，非标准 API 面；用法同 <see cref="SafetyUiHost"/>）。
/// <para>
/// 存在的理由有三条，都不是"为了好看"：
/// </para>
/// <list type="number">
/// <item>6.1.3 要求「时钟回拨不得延长许可」——回拨保护只能建立在**单一取时点**上，
/// 散落各处读系统时间时，任何一处漏掉保护都会让整个保护失效；</item>
/// <item>可测性：许可到期、审计按日分片、降级阈值（2.6.2 的 30 秒）都是时间驱动行为，
/// 不能在自检里被复现就无法给出 9.6.3 要求的证据；</item>
/// <item>一致性：审计时间戳、分片边界、许可判定、守护心跳若各读各的时钟，
/// 会出现"同一条记录里两个时间来自不同基准"的情形。</item>
/// </list>
/// <para>
/// 全仓**唯一**允许直接读系统时间的地方是本接口的实现类；其余位置一律经本接口取值。
/// </para>
/// </summary>
public interface ISafetyClock
{
    /// <summary>取当前时刻。实现**应当**保证单调（不因系统回拨而倒退）。</summary>
    DateTimeOffset Now();
}
