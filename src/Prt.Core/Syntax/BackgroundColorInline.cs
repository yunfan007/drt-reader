namespace Prt.Core.Syntax;

/// <summary>背景色 `[[bg:命名色]]…[[/bg]]`（标准 7.5，CORE）。</summary>
public sealed class BackgroundColorInline : PrtInline
{
    public NamedColor Color { get; set; }

    public List<PrtInline> Children { get; } = new();
}
