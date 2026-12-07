using System;

namespace Perisc.Safety;

/// <summary>终止事件的事后解释（4.6 Explain）。</summary>
public sealed class TerminationExplanation
{
    public TerminationExplanation(string eventId, string rule, string target,
                                  string programId, DateTimeOffset time, string evidence)
    {
        EventId = eventId ?? throw new ArgumentNullException(nameof(eventId));
        Rule = rule ?? throw new ArgumentNullException(nameof(rule));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        ProgramId = programId ?? throw new ArgumentNullException(nameof(programId));
        Time = time;
        Evidence = evidence ?? throw new ArgumentNullException(nameof(evidence));
    }

    public string EventId { get; internal set; }
    public string Rule { get; internal set; }
    public string Target { get; internal set; }
    public string ProgramId { get; internal set; }
    public DateTimeOffset Time { get; internal set; }
    public string Evidence { get; internal set; }
}
