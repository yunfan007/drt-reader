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
