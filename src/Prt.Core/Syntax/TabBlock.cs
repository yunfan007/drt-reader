using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>选项卡中的一个标签页（标准 8.4）。</summary>
public sealed class TabBlock : PrtBlock
{
    public string? Name { get; set; }

    public List<PrtBlock> Children { get; } = new();
}
