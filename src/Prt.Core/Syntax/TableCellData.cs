namespace Prt.Core.Syntax;

/// <summary>表格单元格。</summary>
public sealed class TableCellData
{
    /// <summary>单元格原始文本（未解析行内标记）。</summary>
    public string RawText { get; set; } = string.Empty;

    /// <summary>单元格行内内容。</summary>
    public List<PrtInline> Inlines { get; } = new();

    /// <summary>跨列数（colspan）。1 表示不合并。由左侧主格承载。</summary>
    public int ColumnSpan { get; set; } = 1;

    /// <summary>跨行数（rowspan）。1 表示不合并。由上方主格承载。</summary>
    public int RowSpan { get; set; } = 1;

    /// <summary>该单元格是否已被其他合并单元格覆盖（自身不产生内容）。</summary>
    public bool IsCovered { get; set; }

    /// <summary>该单元格是否为合并标记（`++` / `^^`）。</summary>
    public bool IsMergeMarker { get; set; }

    /// <summary>
    /// 该格在**源码行内**的起点（相对该行文本；解析器切分时给出）。
    /// <para>
    /// -1 表示这一格在源码里没有对应分段（行被补齐到列数时凭空加的格）——写入侧据此拒绝，
    /// 而不是把内容写到一个不存在的位置上。"段数 == 列数"就由这一对字段保证，不靠现场反推。
    /// </para>
    /// </summary>
    public int SourceStart { get; set; } = -1;

    /// <summary>该格在源码行内的长度（<see cref="SourceStart"/> 为 -1 时无意义）。</summary>
    public int SourceLength { get; set; }

    /// <summary>该格在源码行里是否真有对应分段（见 <see cref="SourceStart"/>）。</summary>
    public bool HasSourceSpan => SourceStart >= 0;

    /// <summary>该格在源码行内的结束下标（不含）；无对应分段时为 -1。</summary>
    public int SourceEnd => HasSourceSpan ? SourceStart + SourceLength : -1;
}
