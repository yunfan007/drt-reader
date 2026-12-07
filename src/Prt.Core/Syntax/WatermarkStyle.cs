namespace Prt.Core.Syntax;

/// <summary>文档水印参数（标准 8.5）。</summary>
public sealed class WatermarkStyle
{
    /// <summary>水印文字；不做行内解析，按字面呈现。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>旋转角度（度，逆时针为正，−90 至 90）。</summary>
    public int Angle { get; set; } = 45;

    /// <summary>不透明度（0–1，最多两位小数）。</summary>
    public double Opacity { get; set; } = 0.08;

    /// <summary>水印颜色（命名色）。</summary>
    public NamedColor Color { get; set; } = NamedColor.Gray;

    /// <summary>水印字号（8–200 磅）。</summary>
    public int Size { get; set; } = 48;
}
