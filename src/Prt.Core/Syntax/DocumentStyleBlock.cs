namespace Prt.Core.Syntax;

/// <summary>
/// 文档级样式声明 `::: style`（标准 8.5，CORE）：全文档默认对齐 / 字体 / 字号 / 底纹 / 水印。
/// 该块不渲染到正文，只改呈现默认值。
/// </summary>
public sealed class DocumentStyleBlock : PrtBlock
{
    /// <summary>正文默认对齐（`align` 键）。</summary>
    public TextAlignment? Align { get; set; }

    /// <summary>正文字族回退链（`font` 键），原文保存，按书写顺序取第一个可用者。</summary>
    public IReadOnlyList<string> FontChain { get; set; } = Array.Empty<string>();

    /// <summary>正文默认字号（`size` 键，8–72 磅）。</summary>
    public int? FontSize { get; set; }

    /// <summary>文档底纹（`background` 键，命名色）。</summary>
    public NamedColor? Background { get; set; }

    /// <summary>文档水印（`watermark` 键）。</summary>
    public WatermarkStyle? Watermark { get; set; }

    /// <summary>块体原文（含换行），供源码回写原样保留。</summary>
    public string RawBody { get; set; } = string.Empty;
}
