using System;

namespace Perisc.Safety;

/// <summary>拦截层的裁决结果（4.5 Report）：未申报一律 Deny。</summary>
public sealed class InterceptReport
{
    public InterceptReport(DecisionStatus status, PssCode code, string detail)
    {
        Status = status;
        Code = code;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
    }

    public DecisionStatus Status { get; internal set; }
    public PssCode Code { get; internal set; }
    public string Detail { get; internal set; }
}
