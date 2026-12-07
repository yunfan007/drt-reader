namespace Prt.Core.Syntax;

/// <summary>
/// 表格模型，同时服务于简化写法（管道表，10.1）与完整写法（`::: table`，10.2/10.3）。
/// </summary>
public sealed class TableModel
{
    /// <summary>列数。</summary>
    public int ColumnCount { get; set; }

    /// <summary>各列对齐方式（长度与 ColumnCount 一致，可含 null 表示默认）。</summary>
    public List<TableAlignment?> Alignments { get; } = new();

    public List<TableRowData> HeaderRows { get; } = new();

    public List<TableRowData> BodyRows { get; } = new();

    public List<TableRowData> FooterRows { get; } = new();

    /// <summary>是否存在表尾分隔行 `|==|`。</summary>
    public bool HasFooterSeparator { get; set; }

    /// <summary>列声明（仅声明式表格 9.2）；管道表为空。</summary>
    public List<TableColumn> Columns { get; } = new();

    /// <summary>是否来自声明式表格（9.2）。</summary>
    public bool IsDeclared => Columns.Count > 0;
}
