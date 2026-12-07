using System;

namespace Perisc.Safety;

/// <summary>SafeGuardClient 配置（4.7）：通知窗口 0 ~ 2000 ms，默认 200（2.4）。</summary>
public sealed class SafeGuardOptions
{
    public SafeGuardOptions(string? pipeName = null, TimeSpan? heartbeatInterval = null,
                            int terminationNoticeWindowMs = 200,
                            IntegrationMode mode = IntegrationMode.Native)
    {
        PipeName = pipeName ?? SafeGuardClient.DefaultPipeName;
        HeartbeatInterval = heartbeatInterval;
        TerminationNoticeWindowMs = terminationNoticeWindowMs;
        Mode = mode;
    }

    /// <summary>默认 SafeGuardClient.DefaultPipeName（5.2）。</summary>
    public string PipeName { get; internal set; }

    /// <summary>默认 5 秒；上限 30 秒（12.2）。</summary>
    public TimeSpan? HeartbeatInterval { get; internal set; }

    /// <summary>0 ~ 2000 ms，默认 200；0 表示不通知直接终止（2.4）。</summary>
    public int TerminationNoticeWindowMs { get; internal set; }

    /// <summary>接入模式（2.7）。</summary>
    public IntegrationMode Mode { get; internal set; }
}
