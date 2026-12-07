namespace Prt.Core.Syntax;

/// <summary>字号 `[[size:档位]]…[[/size]]`（标准 7.5，CORE）。</summary>
public sealed class SizeInline : PrtInline
{
    public FontSizeScale Size { get; set; }

    public List<PrtInline> Children { get; } = new();
}
