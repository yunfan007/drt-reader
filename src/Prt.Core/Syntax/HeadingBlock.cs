using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>标题（标准 8.2，CORE）：`#` 到 `######`。</summary>
public sealed class HeadingBlock : PrtBlock
{
    /// <summary>层级 1–6。</summary>
    public int Level { get; set; } = 1;

    public List<PrtInline> Inlines { get; } = new();

    /// <summary>结构解析阶段填充的自动编号文本（隐式章节编号）。</summary>
    public string? AssignedNumber { get; set; }

    /// <summary>纯文本标题内容（用于目录与交叉引用）。</summary>
    public string PlainText { get; set; } = string.Empty;
}
