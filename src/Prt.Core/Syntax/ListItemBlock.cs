using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>列表项。任务清单项以 `[ ]` / `[x]` 起始（标准 8.2，EXT）。</summary>
public sealed class ListItemBlock : PrtBlock
{
    /// <summary>是否含任务清单复选框。</summary>
    public bool IsTask { get; set; }

    /// <summary>任务是否已完成（`[x]`）。</summary>
    public bool IsChecked { get; set; }

    /// <summary>该项的行内内容。</summary>
    public List<PrtInline> Inlines { get; } = new();

    /// <summary>该项下的子块（嵌套列表或续段）。</summary>
    public List<PrtBlock> Children { get; } = new();
}
