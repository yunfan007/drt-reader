using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>公式（`::: equation`，标准 9.4，EXT）。</summary>
public sealed class EquationBlock : PrtBlock, IReferenceable
{
    public string? Id { get; set; }

    public string? Caption { get; set; }

    /// <summary>公式源码（LaTeX/ASCII）。本实现按第 13 章降级为代码块呈现。</summary>
    public string Source { get; set; } = string.Empty;

    public string? AssignedNumber { get; set; }

    public ReferenceTargetKind TargetKind => ReferenceTargetKind.Equation;

    string? IReferenceable.Caption => Caption;
}
