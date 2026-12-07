using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>简化表格（管道表，标准 10.1，CORE）。</summary>
public sealed class PipeTableBlock : PrtBlock
{
    public TableModel Table { get; set; } = new();
}
