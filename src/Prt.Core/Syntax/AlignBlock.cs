using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>对齐块（`::: align`，标准 12.1，CORE）。</summary>
public sealed class AlignBlock : PrtBlock
{
    public TextAlignment Align { get; set; } = TextAlignment.Left;

    public List<PrtBlock> Children { get; } = new();
}
