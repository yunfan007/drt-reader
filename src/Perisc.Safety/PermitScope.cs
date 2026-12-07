using System;

namespace Perisc.Safety;

/// <summary>许可范围（4.7）：RemainingUses 由模块权威扣减（6.1.3）。</summary>
public sealed class PermitScope
{
    public PermitScope(string action, string target, MatchMode matchMode, DateTimeOffset expiresAt, int remainingUses)
    {
        Action = action ?? throw new ArgumentNullException(nameof(action));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        MatchMode = matchMode;
        ExpiresAt = expiresAt;
        RemainingUses = remainingUses;
    }

    public string Action { get; internal set; }
    public string Target { get; internal set; }
    public MatchMode MatchMode { get; internal set; }
    public DateTimeOffset ExpiresAt { get; internal set; }
    public int RemainingUses { get; internal set; }
}
