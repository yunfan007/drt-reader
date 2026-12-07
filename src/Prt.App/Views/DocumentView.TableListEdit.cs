using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P3（表格与列表）：列表标记互换、表格对齐值、表格形态互转、单元格合并与拆分。
//
// 三条口径（与 P1/P2 一致）：
//   · **只改该改的那些行**：列表标记只替换"缩进 + 标记 + 任务框"那一段，正文一字不动；
//     对齐值只重建对齐分隔行，数据行不动。
//   · **合并会丢内容，所以必须拒绝而不是照做**：PRT 里 `++` / `^^` 所在格"不产生自身内容"，
//     因此只允许合并**空格**；格里有字就说明白为什么不做。
//   · **拆分走源码级标记清除**：含合并的表整类拒绝单元格级定位（模型格数与源码分段不再一一对应），
//     所以拆分按"行"清掉 `++` / `^^` 标记——标记格按标准本就没有内容，清除不会丢数据。
public partial class DocumentView : UserControl
{
    // ─────────────────────────────── 列表：标记互换 ───────────────────────────────

    /// <summary>把列表条目的标记换成指定类型（缩进与正文保持不变）。</summary>
    internal bool SetListItemMarker(ListItemBlock item, ListMarkerKind kind, out string reason)
    {
        ArgumentNullException.ThrowIfNull(item);
        reason = string.Empty;

        if (!TryGetListItemParts(item, out var lineNumber, out var indent, out var body, out reason))
        {
            return false;
        }

        var bullet = ExistingBullet(item, lineNumber);
        var marker = kind switch
        {
            ListMarkerKind.Bullet => bullet,
            ListMarkerKind.Ordered => OrderedNumber(item) + ".",
            ListMarkerKind.TaskUnchecked => bullet.TrimEnd() + " [ ]",
            _ => bullet.TrimEnd() + " [x]",
        };

        var newLine = indent + marker + " " + body;
        if (!TryReplaceLine(lineNumber, newLine, out reason))
        {
            return false;
        }

        AfterStructureEdit(Localizer.T("status.table.markerchanged", DescribeMarker(kind)));
        return true;
    }

    private static string DescribeMarker(ListMarkerKind kind) => kind switch
    {
        ListMarkerKind.Bullet => Localizer.T("table.marker.bullet"),
        ListMarkerKind.Ordered => Localizer.T("table.marker.ordered"),
        ListMarkerKind.TaskUnchecked => Localizer.T("table.marker.taskunchecked"),
        ListMarkerKind.TaskChecked => Localizer.T("table.marker.taskchecked"),
        _ => Localizer.T("table.marker.plain"),
    };

    /// <summary>把条目行拆成"缩进 + 正文"（标记整段丢掉，由调用方按新标记重建）。</summary>
    private bool TryGetListItemParts(
        ListItemBlock item,
        out int lineNumber,
        out string indent,
        out string body,
        out string reason)
    {
        lineNumber = item.Line;
        indent = string.Empty;
        body = string.Empty;
        reason = string.Empty;

        if (!TryGetLineText(Math.Max(1, lineNumber), out var line))
        {
            reason = Localizer.T("reason.table.itemline");
            return false;
        }

        var bodyStart = SkipListMarker(line, 0);
        if (bodyStart <= 0)
        {
            reason = Localizer.T("reason.table.itemmarker");
            return false;
        }

        var index = 0;
        while (index < line.Length && line[index] == ' ')
        {
            index++;
        }

        indent = line[..index];
        body = line[bodyStart..];
        return true;
    }

    /// <summary>条目原有的无序标记字符（`-` / `*` / `+`），不是无序条目时给 `-`。</summary>
    private string ExistingBullet(ListItemBlock item, int lineNumber)
    {
        if (!TryGetLineText(Math.Max(1, lineNumber), out var line))
        {
            return "-";
        }

        var index = 0;
        while (index < line.Length && line[index] == ' ')
        {
            index++;
        }

        return index < line.Length && line[index] is '-' or '*' or '+'
            ? line[index].ToString()
            : "-";
    }

    /// <summary>条目在所属列表里的序号（1 起；取不到时给 1）——这就是"序号延续"。</summary>
    private int OrderedNumber(ListItemBlock item)
    {
        if (TryFindParent(item, out var parent) && parent is ListBlock list)
        {
            var index = list.Items.FindIndex(candidate => ReferenceEquals(candidate, item));
            if (index >= 0)
            {
                return index + 1;
            }
        }

        return 1;
    }

    // ─────────────────────────────── 表格：对齐值与形态 ───────────────────────────────

    /// <summary>改某一列的对齐值：只重建对齐分隔行，数据行不动。</summary>
    internal bool SetTableColumnAlignment(TableCellTarget target, TableColumnAlignment alignment, out string reason)
    {
        ArgumentNullException.ThrowIfNull(target);
        reason = string.Empty;

        // 完整表没有对齐分隔行：对齐写在列声明里（`### 列名 | align=end`，9.2.1），改那里。
        if (target.TableBlock is TableBlock declared && declared.Table.IsDeclared)
        {
            return SetDeclaredColumnAlignment(declared, target, alignment, out reason);
        }

        if (!TryFindTableSeparatorLine(target.TableBlock, out var separatorLine, out reason))
        {
            return false;
        }

        if (!TryGetLineText(separatorLine, out var separatorText))
        {
            reason = Localizer.T("reason.table.sepline");
            return false;
        }

        var segments = SplitTableRowSegments(separatorText, out _).Select(segment => segment.Trim()).ToList();
        if (target.CellIndex < 0 || target.CellIndex >= segments.Count)
        {
            reason = Localizer.T("reason.table.segindex");
            return false;
        }

        segments[target.CellIndex] = alignment switch
        {
            TableColumnAlignment.Left => ":--",
            TableColumnAlignment.Center => ":-:",
            _ => "--:",
        };

        if (!TryReplaceLine(separatorLine, BuildTableSeparatorLine(segments), out reason))
        {
            return false;
        }

        AfterStructureEdit(Localizer.T("status.table.alignmentchanged", target.CellIndex + 1, DescribeAlignment(alignment)));
        return true;
    }

    private static string DescribeAlignment(TableColumnAlignment alignment) => alignment switch
    {
        TableColumnAlignment.Left => Localizer.T("table.alignment.left"),
        TableColumnAlignment.Center => Localizer.T("table.alignment.center"),
        _ => Localizer.T("table.alignment.right"),
    };

    /// <summary>完整表的对齐改在列声明行上：只动该列的 `### ` 行，属性顺序与其它属性保持不变。</summary>
    private bool SetDeclaredColumnAlignment(
        TableBlock table,
        TableCellTarget target,
        TableColumnAlignment alignment,
        out string reason)
    {
        reason = string.Empty;
        var alignText = alignment switch
        {
            TableColumnAlignment.Center => "center",
            TableColumnAlignment.Right => "end",
            _ => "start",
        };

        var last = Math.Max(table.Line, table.EndLine);
        var seen = -1;
        for (var line = table.Line; line <= last; line++)
        {
            if (!TryGetLineText(line, out var text))
            {
                continue;
            }

            var trimmed = text.TrimStart();
            if (!trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                continue;
            }

            seen++;
            if (seen != target.CellIndex)
            {
                continue;
            }

            var items = trimmed[4..].Split('|').Select(item => item.Trim()).ToList();
            var replaced = false;
            for (var i = 1; i < items.Count; i++)
            {
                if (items[i].StartsWith("align=", StringComparison.Ordinal))
                {
                    items[i] = "align=" + alignText;
                    replaced = true;
                }
            }

            if (!replaced)
            {
                items.Add("align=" + alignText);
            }

            if (!TryReplaceLine(line, "### " + string.Join(" | ", items), out reason))
            {
                return false;
            }

            AfterStructureEdit(Localizer.T("status.table.alignmentchanged", target.CellIndex + 1, DescribeAlignment(alignment)));
            return true;
        }

        reason = Localizer.T("reason.table.segindex");
        return false;
    }

    /// <summary>找该表格的对齐分隔行（源范围内的第一条分隔行）。</summary>
    private bool TryFindTableSeparatorLine(PrtBlock tableBlock, out int separatorLine, out string reason)
    {
        separatorLine = 0;
        reason = string.Empty;

        for (var line = tableBlock.Line; line <= Math.Max(tableBlock.Line, tableBlock.EndLine); line++)
        {
            if (TryGetLineText(line, out var text) && IsTableSeparatorLine(text))
            {
                separatorLine = line;
                return true;
            }
        }

        reason = Localizer.T("reason.table.noseparator");
        return false;
    }

    /// <summary>
    /// 在「管道表」与「完整表」之间互转（标准 9.3）。
    /// <para>
    /// 完整表就是声明式表格：围栏里是列声明 + `Line` 单元行，不是把管道行塞进围栏
    /// （那样既没有列名、也拿不到单元格寻址，9.2.1 要求报错）。两个方向都走
    /// <see cref="TableFormConverter"/>；反方向会丢东西时拒绝并逐项说明，而不是默默丢。
    /// </para>
    /// </summary>
    internal bool ConvertTableForm(PrtBlock tableBlock, bool toFullTable, out string reason)
    {
        ArgumentNullException.ThrowIfNull(tableBlock);
        reason = string.Empty;

        if (tableBlock is not (PipeTableBlock or TableBlock))
        {
            reason = Localizer.T("reason.table.notable");
            return false;
        }

        var model = tableBlock is PipeTableBlock pipe ? pipe.Table : ((TableBlock)tableBlock).Table;
        if (model.ColumnCount <= 0)
        {
            reason = Localizer.T("reason.table.nobody");
            return false;
        }

        string replacement;
        if (toFullTable)
        {
            var builder = new StringBuilder("::: table");
            if (tableBlock is TableBlock existing)
            {
                if (!string.IsNullOrEmpty(existing.Id))
                {
                    builder.Append(" id=\"").Append(existing.Id).Append('"');
                }

                if (!string.IsNullOrEmpty(existing.Caption))
                {
                    builder.Append(" caption=\"").Append(existing.Caption).Append('"');
                }

                if (existing.TableAlign is { } align && align != TableAlignment.Left)
                {
                    builder.Append(" align=\"").Append(align == TableAlignment.Center ? "center" : "right").Append('"');
                }
            }

            builder.Append(Newline);
            foreach (var line in TableFormConverter.ToDeclaredLines(model))
            {
                builder.Append(line).Append(Newline);
            }

            builder.Append("::: end table");
            replacement = builder.ToString();
        }
        else
        {
            // 转成管道表会丢掉块头的 id / caption：带了就说清楚为什么不做，而不是默默丢。
            if (TryGetBlockHeaderParameters(tableBlock, out var parameters) && parameters.Count > 0)
            {
                reason = Localizer.T("reason.table.headerparams", string.Join("、", parameters));
                return false;
            }

            var pipeLines = TableFormConverter.ToPipeLines(model, out var losses);
            if (losses.Count > 0)
            {
                reason = Localizer.T("reason.table.lossy", string.Join("、", losses));
                return false;
            }

            replacement = string.Join(Newline, pipeLines);
        }

        var replace = ReplaceBlockSource(
            tableBlock,
            replacement,
            toFullTable ? Localizer.T("status.table.converted.full") : Localizer.T("status.table.converted.pipe"));

        if (!replace)
        {
            reason = Localizer.T("reason.table.norange");
        }

        return replace;
    }

    /// <summary>块的块头参数名（转形态前用来判断"会不会丢东西"）。</summary>
    private static bool TryGetBlockHeaderParameters(PrtBlock block, out IReadOnlyList<string> parameters)
    {
        parameters = block.BlockHeader is { Parameters.Count: > 0 } header
            ? header.Parameters.Select(parameter => parameter.Name).ToList()
            : Array.Empty<string>();
        return parameters.Count > 0;
    }

    // ─────────────────────────────── 表格：合并与拆分 ───────────────────────────────

    /// <summary>
    /// 把目标格并入左侧（跨列 `++`）/ 上方（跨行 `^^`）的主格。
    /// <para>只有**空**格能被合并：`++` / `^^` 所在格按标准不产生自身内容，合并有字的格等于删字。</para>
    /// </summary>
    internal bool MergeTableCell(TableCellTarget target, bool horizontal, out string reason)
    {
        ArgumentNullException.ThrowIfNull(target);
        reason = string.Empty;

        // 完整表的合并是单元格行尾的 `^N` / `vM`，不是独立标记格：右键合并只处理管道表。
        if (target.TableBlock is TableBlock declared && declared.Table.IsDeclared)
        {
            reason = Localizer.T("reason.table.declaredmerge");
            return false;
        }

        if (!TryGetTableRows(target.TableBlock, out var rows, out reason))
        {
            return false;   // 已含合并 / 不可编辑的表格在这里就会带着原因返回
        }

        if (target.RowIndex < 0 || target.RowIndex >= rows.Count)
        {
            reason = Localizer.T("reason.struct.rowindex");
            return false;
        }

        if (horizontal && target.CellIndex <= 0)
        {
            reason = Localizer.T("reason.table.mergeleft");
            return false;
        }

        if (!horizontal && target.RowIndex <= 0)
        {
            reason = Localizer.T("reason.table.mergeup");
            return false;
        }

        var row = rows[target.RowIndex];
        if (!TryGetLineText(row.Line, out var lineText))
        {
            reason = Localizer.T("reason.table.rowread");
            return false;
        }

        var cells = SplitTableRowSegments(lineText, out _).Select(segment => segment.Trim()).ToList();
        if (target.CellIndex >= cells.Count)
        {
            reason = Localizer.T("reason.table.segindex2");
            return false;
        }

        if (cells[target.CellIndex].Length > 0)
        {
            reason = Localizer.T("reason.table.cellcontent", cells[target.CellIndex]);
            return false;
        }

        cells[target.CellIndex] = horizontal ? "++" : "^^";
        if (!TryReplaceLine(row.Line, BuildTableRowLine(cells), out reason))
        {
            return false;
        }

        AfterStructureEdit(horizontal ? Localizer.T("status.table.merged.left") : Localizer.T("status.table.merged.up"));
        return true;
    }

    /// <summary>
    /// 拆开合并：清掉目标表格里的 `++` / `^^` 标记。
    /// <para>
    /// 含合并的表整类拒绝单元格级定位（模型格数与源码分段不再一一对应），所以这里按**行**或**整表**
    /// 清标记——标记格按标准本就没有内容，清除不会丢数据；菜单文案也照这个粒度写，
    /// 不假装能精确到"某一个合并"。
    /// </para>
    /// </summary>
    internal bool SplitTableMerges(PrtBlock tableBlock, bool wholeTable, int onlyLine, out string reason)
    {
        ArgumentNullException.ThrowIfNull(tableBlock);
        reason = string.Empty;

        var last = Math.Max(tableBlock.Line, tableBlock.EndLine);
        var cleared = 0;
        var edits = new List<(int Line, string Text)>();

        for (var line = tableBlock.Line; line <= last; line++)
        {
            if (!wholeTable && line != onlyLine)
            {
                continue;
            }

            if (!TryGetLineText(line, out var lineText) || IsTableSeparatorLine(lineText))
            {
                continue;
            }

            var segments = SplitTableRowSegments(lineText, out _).Select(segment => segment.Trim()).ToList();
            var changed = false;
            for (var i = 0; i < segments.Count; i++)
            {
                if (IsMergeMarker(segments[i]))
                {
                    segments[i] = string.Empty;
                    changed = true;
                }
            }

            if (changed)
            {
                edits.Add((line, BuildTableRowLine(segments)));
                cleared++;
            }
        }

        if (edits.Count == 0)
        {
            reason = wholeTable
                ? Localizer.T("reason.table.nomerges.all")
                : Localizer.T("reason.table.nomerges.row");
            return false;
        }

        // 自下而上替换：上面的行还没动，行偏移始终有效。
        edits.Sort((a, b) => b.Line.CompareTo(a.Line));
        foreach (var (line, text) in edits)
        {
            if (!TryReplaceLine(line, text, out reason))
            {
                return false;
            }
        }

        AfterStructureEdit(Localizer.T("status.table.split", cleared));
        return true;
    }

    /// <summary>该格内容是不是合并标记（`++` / `++2` / `^^` / `^^3`…）。</summary>
    private static bool IsMergeMarker(string cell)
    {
        var text = cell.Trim();
        if (text.Length < 2 || (text[0] != '+' && text[0] != '^'))
        {
            return false;
        }

        var marker = text[0];
        var index = 1;
        while (index < text.Length && text[index] == marker)
        {
            index++;
        }

        if (index < 2)
        {
            return false;
        }

        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        return index == text.Length;
    }

    // ─────────────────────────────── 菜单入口（以右键落点为准） ───────────────────────────────

    /// <summary>菜单入口：改右键落点所在列的标记类型。</summary>
    private void ApplyListMarker(ListMarkerKind kind)
    {
        if (_lastPreviewItem is not { } item)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.table.needitem2"));
            return;
        }

        if (!SetListItemMarker(item, kind, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>菜单入口：改右键落点所在列的对齐值。</summary>
    private void ApplyTableAlignment(TableColumnAlignment alignment)
    {
        if (_lastPreviewCell is not { } cell)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.table.needcell.align"));
            return;
        }

        if (!SetTableColumnAlignment(cell, alignment, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>菜单入口：转换右键落点所在表格的形态。</summary>
    private void ApplyTableForm(bool toFullTable)
    {
        if (_lastPreviewCell?.TableBlock is not { } table)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.table.needcell.form"));
            return;
        }

        if (!ConvertTableForm(table, toFullTable, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>菜单入口：把右键落点所在的格并入左侧 / 上方的主格。</summary>
    private void ApplyTableCellMerge(bool horizontal)
    {
        if (_lastPreviewCell is not { } cell)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.table.needcell.merge"));
            return;
        }

        if (!MergeTableCell(cell, horizontal, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>菜单入口：拆开右键落点所在行（或整张表）的合并标记。</summary>
    private void ApplyTableSplit(bool wholeTable)
    {
        if (_lastPreviewCell is not { } cell)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.table.needcell.split"));
            return;
        }

        // 含合并的表整类拒绝单元格级定位（模型格数与源码分段不再一一对应），
        // 而拆分恰恰只在这种表上有意义——所以这里按**源码行**定位，不拿模型行号当门禁。
        var line = FirstTableDataLine(cell.TableBlock, cell.RowIndex);
        if (!SplitTableMerges(cell.TableBlock, wholeTable, line, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>含合并时模型行不可用，退回源码：第 <paramref name="rowIndex"/> 条数据行（跳过对齐分隔行）。</summary>
    private int FirstTableDataLine(PrtBlock tableBlock, int rowIndex)
    {
        var seen = 0;
        for (var line = tableBlock.Line; line <= Math.Max(tableBlock.Line, tableBlock.EndLine); line++)
        {
            if (!TryGetLineText(line, out var text))
            {
                continue;
            }

            var trimmed = text.Trim();
            if (trimmed.Length == 0 || !trimmed.StartsWith('|') || IsTableSeparatorLine(text))
            {
                continue;
            }

            if (seen == Math.Max(0, rowIndex))
            {
                return line;
            }

            seen++;
        }

        return 0;
    }

    // ─────────────────────────────── 公共小工具 ───────────────────────────────

    /// <summary>替换某一行的整行文本（一次选区替换 = 一步撤销；重解析由调用方统一收尾）。</summary>
    private bool TryReplaceLine(int lineNumber, string text, out string reason)
    {
        reason = string.Empty;
        var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, lineNumber));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.table.linerange");
            return false;
        }

        Editor.Select(lineStart, lineLength);
        Editor.SelectedText = text;
        return true;
    }
}


