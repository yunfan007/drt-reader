using System;

namespace Perisc.Safety;

/// <summary>审计查询条件（4.7）：非法取值返回空结果集，不判 BadArg（6.1.1）。</summary>
public sealed class AuditQuery
{
    public AuditQuery(DateTimeOffset? from = null, DateTimeOffset? to = null, string? category = null,
                      string? action = null, AuditDecision? decision = null, bool? degradedOnly = null)
    {
        From = from;
        To = to;
        Category = category;
        Action = action;
        Decision = decision;
        DegradedOnly = degradedOnly;
    }

    public DateTimeOffset? From { get; internal set; }
    public DateTimeOffset? To { get; internal set; }

    /// <summary>"FS" / "NET" / …（9 类之一；非法取值 → 空结果集）。</summary>
    public string? Category { get; internal set; }

    public string? Action { get; internal set; }
    public AuditDecision? Decision { get; internal set; }

    /// <summary>true 表示只看审计降级期间的记录（2.6.1）。</summary>
    public bool? DegradedOnly { get; internal set; }
}
