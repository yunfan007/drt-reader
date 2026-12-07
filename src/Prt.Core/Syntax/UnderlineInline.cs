namespace Prt.Core.Syntax;

/// <summary>下划线 `+…+`（标准 7.2）。</summary>
public sealed class UnderlineInline : PrtInline
{
    public List<PrtInline> Children { get; } = new();
}
