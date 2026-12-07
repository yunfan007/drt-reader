using System;

namespace Perisc.Safety;

/// <summary>写审计 / 守护调用的通用结果（4.7）。</summary>
public sealed class PssResult
{
    public PssResult(PssCode code, string detail, bool degraded = false)
    {
        Code = code;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
        Degraded = degraded;
    }

    public PssCode Code { get; internal set; }
    public string Detail { get; internal set; }
    public bool Degraded { get; internal set; }

    /// <summary>Code == PssCode.Ok。</summary>
    public bool Ok => Code == PssCode.Ok;
}
