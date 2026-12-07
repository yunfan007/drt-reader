using System;

namespace Perisc.Safety;

/// <summary>一次申报的裁决结果（4.3）。</summary>
public sealed class Decision
{
    public Decision(DecisionStatus status, PssCode code, string detail, string requestId, PermitScope? scope = null)
    {
        Status = status;
        Code = code;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
        RequestId = requestId ?? throw new ArgumentNullException(nameof(requestId));
        Scope = scope;
    }

    public DecisionStatus Status { get; internal set; }
    public PssCode Code { get; internal set; }
    public string Detail { get; internal set; }
    public string RequestId { get; internal set; }
    public PermitScope? Scope { get; internal set; }

    /// <summary>Status == DecisionStatus.Allow。</summary>
    public bool IsAllowed => Status == DecisionStatus.Allow;
}
