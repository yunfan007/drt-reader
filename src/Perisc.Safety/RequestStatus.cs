using System;

namespace Perisc.Safety;

/// <summary>某次申报的当前状态（4.3 QueryStatus）。</summary>
public sealed class RequestStatus
{
    public RequestStatus(string requestId, DecisionStatus status, PermitScope? scope)
    {
        RequestId = requestId ?? throw new ArgumentNullException(nameof(requestId));
        Status = status;
        Scope = scope;
    }

    public string RequestId { get; internal set; }
    public DecisionStatus Status { get; internal set; }
    public PermitScope? Scope { get; internal set; }
}
