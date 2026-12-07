using System;

namespace Perisc.Safety;

/// <summary>守护服务终止通知（2.4 / 4.6）。</summary>
public sealed class TerminationNotice
{
    public TerminationNotice(string eventId, string rule, string target, DateTimeOffset deadline)
    {
        EventId = eventId ?? throw new ArgumentNullException(nameof(eventId));
        Rule = rule ?? throw new ArgumentNullException(nameof(rule));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        Deadline = deadline;
    }

    public string EventId { get; internal set; }
    public string Rule { get; internal set; }
    public string Target { get; internal set; }
    public DateTimeOffset Deadline { get; internal set; }
}
