namespace Prt.Core.Syntax;

/// <summary>删除线 `~~…~~`（标准 7.1）。</summary>
public sealed class StrikeInline : PrtInline
{
    public List<PrtInline> Children { get; } = new();
}
