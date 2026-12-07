using Prt.Core.Syntax;

namespace Prt.Core.Structure;

/// <summary>术语表条目（`meta.glossary`，标准 9.1 / 7.4）。</summary>
public sealed class GlossaryEntry
{
    public GlossaryEntry(string term, string definition)
    {
        Term = term;
        Definition = definition;
    }

    /// <summary>术语名，同时作为引用注册表的键。</summary>
    public string Term { get; }

    /// <summary>术语定义文本，用于 `{术语}` 的悬停浮层。</summary>
    public string Definition { get; }
}
