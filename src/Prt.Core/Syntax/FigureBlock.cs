using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>插图（`::: figure`，标准 9.4，EXT）。</summary>
public sealed class FigureBlock : PrtBlock, IReferenceable
{
    public string? Id { get; set; }

    public string? Caption { get; set; }

    /// <summary>图片替代文本。</summary>
    public string? Alt { get; set; }

    /// <summary>图片来源路径。</summary>
    public string? Source { get; set; }

    /// <summary>图片后的补充说明段落。</summary>
    public List<PrtBlock> Children { get; } = new();

    public string? AssignedNumber { get; set; }

    public ReferenceTargetKind TargetKind => ReferenceTargetKind.Figure;

    string? IReferenceable.Caption => Caption;
}
