namespace Prt.Core.Syntax;

/// <summary>表格行。</summary>
public sealed class TableRowData
{
    public List<TableCellData> Cells { get; } = new();

    /// <summary>该行所属区域：表头 / 表体 / 表尾。</summary>
    public TableRowSection Section { get; set; } = TableRowSection.Body;

    public int Line { get; set; } = 1;

    public int Column { get; set; } = 1;

    /// <summary>行标题（声明式表格 9.2.2 的 <c>Line 1 第一季度</c>）；空串表示无。</summary>
    public string RowTitle { get; set; } = string.Empty;

    /// <summary>该行在源码里被 `|` 切出的分段数（含补齐 / 截断之前的事实值）。</summary>
    public int SourceCellCount { get; set; }

    /// <summary>
    /// 模型格与源码分段是否**一一对应**（数量相同且每格都有区间）。
    /// <para>含合并时为 true（合并标记格与被覆盖格都留在 <see cref="Cells"/> 里、且都有区间）；
    /// 只有"行被补齐到列数"或"多余分段被丢弃"时才为 false——那时按逻辑格下标去改源码就会错位。</para>
    /// </summary>
    public bool MatchesSource
        => SourceCellCount > 0 && Cells.Count == SourceCellCount && Cells.TrueForAll(cell => cell.HasSourceSpan);
}
