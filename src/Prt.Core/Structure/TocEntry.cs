using Prt.Core.Syntax;

namespace Prt.Core.Structure;

/// <summary>目录条目（标准 9.3）。</summary>
public sealed class TocEntry
{
    /// <summary>层级（从 1 起）。</summary>
    public int Level { get; set; }

    /// <summary>自动编号文本（可能为空）。</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>标题文本。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>锚点 id（章节才有）。</summary>
    public string? AnchorId { get; set; }

    /// <summary>是否为 section 块（否则为隐式标题块）。</summary>
    public bool IsSection { get; set; }

    /// <summary>是否参与编号（用于 `mode=numbered` 过滤）。</summary>
    public bool IsNumbered { get; set; }

    /// <summary>
    /// 产生该目录条目的源块（section 或标题块）。
    /// 供查看器建立「目录项 → 渲染元素」的映射以实现跳转，渲染器无需依赖顺序约定。
    /// </summary>
    public PrtBlock? Source { get; set; }
}
