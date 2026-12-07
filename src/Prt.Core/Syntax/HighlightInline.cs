namespace Prt.Core.Syntax;

/// <summary>高亮 `==…==`（标准 7.2）。</summary>
public sealed class HighlightInline : PrtInline
{
    public List<PrtInline> Children { get; } = new();
}
