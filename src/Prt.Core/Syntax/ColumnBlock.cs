using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>分栏中的一栏（标准 8.4）。</summary>
public sealed class ColumnBlock : PrtBlock
{
    public List<PrtBlock> Children { get; } = new();
}
