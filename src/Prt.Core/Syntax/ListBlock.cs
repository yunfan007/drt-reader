using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>列表（标准 8.2，CORE 无序/有序；任务清单为 EXT）。</summary>
public sealed class ListBlock : PrtBlock
{
    public bool Ordered { get; set; }

    public int StartNumber { get; set; } = 1;

    public List<ListItemBlock> Items { get; } = new();
}
