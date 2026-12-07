namespace Prt.Core.Syntax;

/// <summary>目录 `[[contents]]`（标准 9.3，CORE）。</summary>
public sealed class ContentsInline : PrtInline
{
    /// <summary>最大层级；null 表示全部层级。</summary>
    public int? Depth { get; set; }

    /// <summary>目录模式：all（默认）或 numbered。</summary>
    public string Mode { get; set; } = "all";
}
