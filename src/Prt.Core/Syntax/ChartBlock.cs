using System.Collections.Generic;
using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>图表（`::: chart`，标准 8.4，EXT）：声明式静态数据，不参与 DJA 求值。</summary>
public sealed class ChartBlock : PrtBlock, IReferenceable
{
    public string? Id { get; set; }

    public string? Caption { get; set; }

    /// <summary><c>bar</c> / <c>line</c> / <c>pie</c>。</summary>
    public string ChartType { get; set; } = "bar";

    /// <summary>首行表头：第一格是分类轴名，其余是系列名。</summary>
    public List<string> Series { get; } = new();

    public string CategoryAxis { get; set; } = "类别";

    public List<string> Categories { get; } = new();

    /// <summary>每行一个分类，值与 <see cref="Series"/> 对齐（不足补 0）。</summary>
    public List<double[]> Values { get; } = new();

    public string? AssignedNumber { get; set; }

    public ReferenceTargetKind TargetKind => ReferenceTargetKind.Figure;

    string? IReferenceable.Caption => Caption;
}
