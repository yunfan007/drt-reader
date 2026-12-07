using System;

namespace Perisc.Safety;

/// <summary>误报白名单条目（4.6 / 6.1.5）：Rule = "&lt;匹配模式&gt; &lt;对象文本&gt;"。</summary>
public sealed class WhitelistEntry
{
    public WhitelistEntry(string rule, string reason, string evidence)
    {
        Rule = rule ?? throw new ArgumentNullException(nameof(rule));
        Reason = reason ?? throw new ArgumentNullException(nameof(reason));
        Evidence = evidence ?? throw new ArgumentNullException(nameof(evidence));
    }

    public string Rule { get; internal set; }
    public string Reason { get; internal set; }
    public string Evidence { get; internal set; }
}
