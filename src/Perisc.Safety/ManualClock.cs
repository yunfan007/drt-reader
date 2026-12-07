using System;

namespace Perisc.Safety;

/// <summary>
/// 手动时钟：时刻完全由调用方推进。
/// <para>
/// 供启动自检使用——自检要在一次进程内验证"到期""回拨 30 秒""跨日分片切换"这类行为，
/// 不可能等真实时间流逝。生产路径不构造此类型。
/// </para>
/// </summary>
public sealed class ManualClock : ISafetyClock
{
    private readonly object _gate = new();
    private DateTimeOffset _now;

    public ManualClock(DateTimeOffset start) => _now = start;

    public DateTimeOffset Now()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    /// <summary>按增量推进（负值即模拟系统回拨）。</summary>
    public void Advance(TimeSpan delta)
    {
        lock (_gate)
        {
            _now += delta;
        }
    }

    /// <summary>直接设定时刻。</summary>
    public void Set(DateTimeOffset value)
    {
        lock (_gate)
        {
            _now = value;
        }
    }
}
