using System;

namespace Perisc.Safety;

/// <summary>许可被改动（撤销/到期/用尽）时的事件参数（4.3）。</summary>
public sealed class PermitChangedEventArgs : EventArgs
{
    public PermitChangedEventArgs(string requestId, DecisionStatus status)
    {
        RequestId = requestId ?? throw new ArgumentNullException(nameof(requestId));
        Status = status;
    }

    public string RequestId { get; internal set; }
    public DecisionStatus Status { get; internal set; }
}
