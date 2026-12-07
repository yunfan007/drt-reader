namespace Prt.Core.Syntax;

/// <summary>前景色 `[[color:命名色]]…[[/color]]`（标准 7.5，CORE）。</summary>
public sealed class ColorInline : PrtInline
{
    public NamedColor Color { get; set; }

    public List<PrtInline> Children { get; } = new();
}
