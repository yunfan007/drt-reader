using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>样式块（`::: text`，标准 12.1，CORE）。</summary>
public sealed class TextStyleBlock : PrtBlock
{
    public NamedColor? Color { get; set; }

    public FontSizeScale? Size { get; set; }

    public TextAlignment? Align { get; set; }

    public bool Bold { get; set; }

    public bool Italic { get; set; }

    public bool Strike { get; set; }

    public List<PrtBlock> Children { get; } = new();
}
