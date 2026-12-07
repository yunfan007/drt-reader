using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>布局块（标准 8.4，EXT）：分栏 / 折叠 / 选项卡。</summary>
public sealed class LayoutBlock : PrtBlock
{
    public LayoutKind Kind { get; set; }

    /// <summary>collapse 的标题。</summary>
    public string? Title { get; set; }

    /// <summary>collapse 是否默认展开。</summary>
    public bool DefaultOpen { get; set; }

    /// <summary>columns 的栏数。</summary>
    public int Columns { get; set; } = 2;

    /// <summary>columns 的各栏。</summary>
    public List<ColumnBlock> ColumnItems { get; } = new();

    /// <summary>tabs 的各标签页。</summary>
    public List<TabBlock> TabItems { get; } = new();

    /// <summary>collapse 的内容。</summary>
    public List<PrtBlock> Children { get; } = new();
}
