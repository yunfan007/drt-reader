namespace Prt.Core.Syntax;

/// <summary>术语链接 `{术语}` 或 `{术语|显示名}`（标准 7.4，EXT）。</summary>
public sealed class TermLinkInline : PrtInline
{
    public string Key { get; set; } = string.Empty;

    public string? DisplayText { get; set; }

    /// <summary>结构解析阶段填充的最终显示文本。</summary>
    public string? ResolvedText { get; set; }

    /// <summary>悬停显示的定义文本（来自 glossary，可选）。</summary>
    public string? Definition { get; set; }

    /// <summary>是否已登记为有效目标。</summary>
    public bool IsRegistered { get; set; }
}
