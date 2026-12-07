namespace Prt.Core.Syntax;

/// <summary>声明式表格的列声明（标准 9.2.1）。</summary>
public sealed class TableColumn
{
    /// <summary>列名：表内唯一，参与单元格寻址与表头渲染（9.2.1）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>取值类型文本（<c>Text</c> / <c>Integer</c> / <c>Decimal</c> / <c>Date</c> / <c>Boolean</c> / …）。</summary>
    public string ValueType { get; set; } = "Text";

    /// <summary>单元格内容相对本列起点的对齐（9.2.1）。</summary>
    public TableAlignment? Align { get; set; }

    /// <summary>列宽提示：<c>auto</c> 或 <c>1%</c>–<c>100%</c>；<c>null</c> 表示未声明。</summary>
    public string? Width { get; set; }

    /// <summary>代表空值的字面记号（如 <c>-</c>）；<c>null</c> 表示不启用（9.2.6）。</summary>
    public string? NullToken { get; set; }
}
