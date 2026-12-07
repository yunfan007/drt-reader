using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>完整表格（`::: table`，标准 10.2/10.3，EXT）。</summary>
public sealed class TableBlock : PrtBlock, IReferenceable
{
    public TableModel Table { get; set; } = new();

    public string? Id { get; set; }

    public string? Caption { get; set; }

    public TableAlignment? TableAlign { get; set; }

    public string? AssignedNumber { get; set; }

    public ReferenceTargetKind TargetKind => ReferenceTargetKind.Table;

    string? IReferenceable.Caption => Caption;
}
