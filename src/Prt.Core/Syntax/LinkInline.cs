namespace Prt.Core.Syntax;

/// <summary>链接 `[文字](url)` 与图片 `![alt](src)`（标准 7.1）。</summary>
public sealed class LinkInline : PrtInline
{
    public bool IsImage { get; set; }

    public string Url { get; set; } = string.Empty;

    /// <summary>图片替代文本（IsImage 为 true 时使用）。</summary>
    public string Alt { get; set; } = string.Empty;

    /// <summary>链接显示文字（IsImage 为 false 时使用）。</summary>
    public List<PrtInline> Children { get; } = new();
}
