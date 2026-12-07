namespace Prt.Core.Syntax;

/// <summary>上标 `^…^`（标准 7.2）。</summary>
public sealed class SuperscriptInline : PrtInline
{
    public List<PrtInline> Children { get; } = new();
}
