using System;

namespace Perisc.Safety;

/// <summary>
/// 单调系统时钟（默认实现）：取本机时刻，但永不小于已观察到的最大值。
/// <para>
/// 这与原 <c>SafetyProcessState.Now()</c> 的行为逐行一致——本次改造只把它从运行时里搬出来，
/// 语义（6.1.3 的回拨保护）没有任何变化。
/// </para>
/// </summary>
public sealed class MonotonicClock : ISafetyClock
{
    private readonly object _gate = new();
    private readonly Func<DateTimeOffset> _source;
    private DateTimeOffset _maxObserved;

    public MonotonicClock()
        : this(() => DateTimeOffset.Now)
    {
    }

    /// <summary>
    /// 带底层取时源的单调时钟。
    /// <para>
    /// 存在的理由：6.1.3 的"回拨不得延长许可"是一条**安全属性**，安全属性必须有可复现的证据
    /// （9.6.3），而"等系统时间真的被回拨"是等不到的。把底层取时源做成依赖，
    /// 自检就能用 <see cref="ManualClock"/> 主动把时间往回调，直接断言保护生效——
    /// 否则这条保护只能靠读代码相信它存在。
    /// </para>
    /// </summary>
    public MonotonicClock(Func<DateTimeOffset> source)
    {
        _source = source;
        _maxObserved = source();
    }

    public MonotonicClock(DateTimeOffset start)
        : this(() => start)
    {
    }

    /// <summary>已观察到的最大值（只读观察，不推进）。</summary>
    public DateTimeOffset MaxObserved
    {
        get
        {
            lock (_gate)
            {
                return _maxObserved;
            }
        }
    }

    public DateTimeOffset Now()
    {
        // 先读底层源，再在锁内取较大者：锁只保护比较与写回，不包住取时调用。
        var now = _source();
        lock (_gate)
        {
            if (now > _maxObserved)
            {
                _maxObserved = now;
            }
            return _maxObserved;
        }
    }
}
