using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Rendering.EditSurface;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 表格单元格的就地编辑与换格（DocumentView 的 partial；从 PreviewEdit 拆出，行为未改）。
// 拆出依据：这一层只处理「单元格 ↔ 源码区间」与 Tab 换格，和块级编辑互不依赖。
public partial class DocumentView
{    // ───────────────────────────── 表格单元格编辑 ─────────────────────────────

    /// <summary>进入一个表格单元格的编辑态（只替换该格的内容元素，表格结构不动）。</summary>
    private bool BeginCellEdit(TableCellTarget target)
    {
        if (Document is null || IsParseInProgress)
        {
            return false;
        }

        // 落点就是当前正在编辑的那一格 → 交给原编辑面继续改；落点是别的格 → 先与上一处了断
        // （上一处写回被拒时它还在编辑态里，不退让就会"改完一格再也改不了别的格"）。
        if (!ShouldYieldCurrentEdit(target.TableBlock, target))
        {
            return false;
        }

        var style = _previewStyle;
        if (style is null)
        {
            return false;
        }

        if (!TryGetCellData(target, out var cell, out var guardReason))
        {
            StatusMessage?.Invoke(this, guardReason);
            return false;
        }

        if (!TryResolveEditHost(target.TableBlock, out var container, out _))
        {
            return false;
        }

        var cellElement = FindTaggedElement(
            container,
            tag => tag is TableCellTarget existing && existing == target);
        if (cellElement is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.cellnoelement"));
            return false;
        }

        var viewportHeight = _previewScroll?.ViewportHeight ?? 600;
        var session = EditSurfaceFactory.CreateForCell(cell, style, viewportHeight);
        if (!EditSurfaceHost.TryReplace(cellElement, session.Root, out var restore))
        {
            return false;
        }

        AttachEditSurfaceHandlers(session.Editor);

        _editBlock = target.TableBlock;
        _editCell = target;
        _editSession = session;
        _editSurfaceStyle = style;
        _editRestore = restore;

        Preview.SetScrollLocked(true);
        AttachTokenChips(session.Editor);
        session.Editor.Focus();
        session.Editor.CaretPosition = session.Editor.Document.ContentEnd;
        StatusMessage?.Invoke(this, Localizer.T("status.preview.cellentered"));
        return true;
    }

    /// <summary>按编辑目标取单元格数据（并校验该表格可做单元格级编辑）。</summary>
    private static bool TryGetCellData(TableCellTarget target, out TableCellData cell, out string reason)
    {
        cell = null!;

        if (!TryGetTableRows(target.TableBlock, out var rows, out reason))
        {
            return false;
        }

        if (target.RowIndex < 0 || target.RowIndex >= rows.Count
            || target.CellIndex < 0 || target.CellIndex >= rows[target.RowIndex].Cells.Count)
        {
            reason = Localizer.T("reason.preview.cellindex");
            return false;
        }

        cell = rows[target.RowIndex].Cells[target.CellIndex];
        return true;
    }

    /// <summary>
    /// 取表格的展平行列表，并校验「单元格与源码分段一一对应」。
    /// <para>
    /// 含合并（跨行 / 跨列 / `++` / `^^`）时，模型里的单元格数与源码里的分段数不再一致，
    /// 单元格级定位必然错位——此时一律拒绝，改由源码栏编辑。
    /// </para>
    /// </summary>
    private static bool TryGetTableRows(PrtBlock tableBlock, out List<TableRowData> rows, out string reason)
    {
        if (!TryGetTableRowsCore(tableBlock, out rows, out reason))
        {
            return false;
        }

        var model = tableBlock switch
        {
            PipeTableBlock pipe => pipe.Table,
            TableBlock table => table.Table,
            _ => null,
        };

        // 含合并的表格不做**单元格文字**编辑：被覆盖的格没有可编辑内容，给输入光标只会误改。
        // 判定与渲染侧共用同一处实现（渲染据此决定是否给出输入光标）。
        // 注意：**结构操作**（增删列、合并、拆分）不受这条限制——它们走源码区间，
        // 由 `MatchesSource`（模型格 ↔ 源码分段一一对应）保证不错位。
        if (model is null || !VirtualPreviewBuilder.SupportsCellEditing(model))
        {
            reason = Localizer.T("reason.preview.tablemerged");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 取表格的展平行列表（不做"含合并即拒绝"的判定）。
    /// <para>结构操作用它：合并单元格的表格同样需要能增删列、能拆开合并。</para>
    /// </summary>
    private static bool TryGetTableRowsCore(PrtBlock tableBlock, out List<TableRowData> rows, out string reason)
    {
        rows = new List<TableRowData>();
        reason = string.Empty;

        var model = tableBlock switch
        {
            PipeTableBlock pipe => pipe.Table,
            TableBlock table => table.Table,
            _ => null,
        };

        if (model is null)
        {
            reason = Localizer.T("reason.preview.notatable");
            return false;
        }

        rows.AddRange(model.HeaderRows);
        rows.AddRange(model.BodyRows);
        rows.AddRange(model.FooterRows);
        return true;
    }

    /// <summary>提交单元格编辑：写回该格在源码行内的文本区间。</summary>
    private void CommitCellEdit()
    {
        if (!TryWriteBackCell(out _, out var note))
        {
            return;
        }

        EndInPlaceEditUi();
        Reparse();
        StatusMessage?.Invoke(this, ComposeCommitStatus(Localizer.T("status.preview.cellcommitted"), note));
    }

    /// <summary>
    /// 把当前单元格的编辑结果写回源码，但不拆编辑态（Tab / Shift+Tab 换格复用）。
    /// <para>调用方负责随后要么 <see cref="BeginCellEdit"/> 换到下一格，要么正常结束编辑。</para>
    /// </summary>
    private bool TryWriteBackCell(out TableCellTarget target, out string note)
    {
        target = null!;
        note = string.Empty;

        var current = _editCell;
        var session = _editSession;
        var style = _editSurfaceStyle;
        if (current is null || session is null || style is null)
        {
            return false;
        }

        var runs = EditSurfaceReader.Read(session.Editor.Document, style, session.Baseline);

        // 单元格只走行内解析：行首的 `- ` / `> ` / `//` 在这里就是普通文字（P1 上下文判定）。
        var write = InlineMarkupWriter.TryWrite(runs, MarkupTarget.InlineOnly);
        if (!write.Success)
        {
            ReportWriteRefused(write.FailureReason);
            return false;
        }

        if (!TryGetCellRange(current, out var start, out var end, out var rangeReason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.writeback.refused", rangeReason));
            return false;
        }

        var markup = NormalizeNewlines(write.Markup);
        note = write.Note;

        Editor.Select(start, end - start);
        Editor.SelectedText = markup;

        _debounce.Stop();
        target = current;
        return true;
    }

    /// <summary>
    /// Tab / Shift+Tab 在表格单元格之间移动（与 WPS / Excel 一致的连续录入手势）。
    /// <para>
    /// 先把当前格写回，再进入下一格；到表格末尾时停在最后一格并说明，不擅自加行——
    /// 加行是结构改动，必须由用户明确选择（右键「插入行」或源码栏）。
    /// </para>
    /// </summary>
    private void MoveToAdjacentCell(bool backwards)
    {
        if (_editCell is not { } current || _editSession is null)
        {
            return;
        }

        if (!TryGetTableRows(current.TableBlock, out var rows, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var row = current.RowIndex;
        var cell = current.CellIndex;
        if (backwards)
        {
            cell--;
            if (cell < 0)
            {
                row--;
                if (row < 0)
                {
                    StatusMessage?.Invoke(this, Localizer.T("status.preview.cellfirst"));
                    return;
                }

                cell = rows[row].Cells.Count - 1;
            }
        }
        else
        {
            cell++;
            if (cell >= rows[row].Cells.Count)
            {
                row++;
                cell = 0;
                if (row >= rows.Count)
                {
                    // 表尾 Tab：先把本格写回，再补一行空行（列数取全表最大列数）。
                    // 这是 WPS / Excel 的连续录入手势；补行后结束本轮就地编辑，避免拿着
                    // 已被重解析替换的旧块引用继续改。
                    if (!TryWriteBackCell(out var tail, out var tailNote))
                    {
                        return;
                    }

                    var columnCount = Math.Max(1, rows.Max(r => r.Cells.Count));
                    var newRow = BuildTableRowLine(Enumerable.Repeat(string.Empty, columnCount).ToArray());
                    if (!TryInsertLineAfter(rows[rows.Count - 1].Line, newRow, out var insertReason))
                    {
                        StatusMessage?.Invoke(this, insertReason);
                        return;
                    }

                    EndInPlaceEditUi();
                    AfterStructureEdit(ComposeCommitStatus(
                        Localizer.T("status.struct.rowinserted.below"), tailNote));
                    return;
                }
            }
        }

        if (!TryWriteBackCell(out var written, out var note))
        {
            return;
        }

        if (!BeginCellEditAt(written.TableBlock, row, cell))
        {
            // 下一格进不去（例如该格被合并覆盖）：退回"已提交并退出"，别把编辑面留在半拆状态。
            EndInPlaceEditUi();
            Reparse();
        }

        StatusMessage?.Invoke(this, ComposeCommitStatus(Localizer.T("status.preview.cellcommitted"), note));
    }

    /// <summary>
    /// 计算单元格文本在源码中的区间：按该行的源行号取行，再以竖线切分，
    /// 第 <see cref="TableCellTarget.CellIndex"/> 段即该格内容（去掉首尾竖线造成的空段）。
    /// </summary>
    private bool TryGetCellRange(TableCellTarget target, out int start, out int end, out string reason)
    {
        start = 0;
        end = 0;

        if (!TryGetTableRows(target.TableBlock, out var rows, out reason))
        {
            return false;
        }

        if (target.RowIndex < 0 || target.RowIndex >= rows.Count)
        {
            reason = Localizer.T("reason.preview.rowindex");
            return false;
        }

        var row = rows[target.RowIndex];
        var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, row.Line));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.preview.rowlocate");
            return false;
        }

        var segments = SplitTableRowSegments(Editor.Text.Substring(lineStart, lineLength), out var offsets);
        if (segments.Count != row.Cells.Count)
        {
            reason = Localizer.T("reason.preview.rowmismatch");
            return false;
        }

        if (target.CellIndex < 0 || target.CellIndex >= segments.Count)
        {
            reason = Localizer.T("reason.preview.colindex");
            return false;
        }

        var raw = segments[target.CellIndex];
        var leading = raw.Length - raw.TrimStart().Length;
        start = lineStart + offsets[target.CellIndex] + leading;
        end = lineStart + offsets[target.CellIndex] + raw.TrimEnd().Length;
        return end >= start;
    }

    /// <summary>
    /// 以竖线把表格行切成单元格分段，并给出各段在行内的起始下标。
    /// <para>行首 / 行尾的竖线会产生空段，按约定去掉；`| a | b |` 因此得到两段。</para>
    /// </summary>
    private static List<string> SplitTableRowSegments(string line, out List<int> offsets)
    {
        var segments = new List<string>();
        offsets = new List<int>();

        var index = 0;
        while (true)
        {
            var pipe = line.IndexOf('|', index);
            var segmentEnd = pipe < 0 ? line.Length : pipe;
            segments.Add(line[index..segmentEnd]);
            offsets.Add(index);
            if (pipe < 0)
            {
                break;
            }

            index = pipe + 1;
        }

        if (segments.Count > 0 && segments[0].Trim().Length == 0)
        {
            segments.RemoveAt(0);
            offsets.RemoveAt(0);
        }

        if (segments.Count > 0 && segments[^1].Trim().Length == 0)
        {
            segments.RemoveAt(segments.Count - 1);
            offsets.RemoveAt(offsets.Count - 1);
        }

        return segments;
    }

    /// <summary>
    /// 提交就地编辑：把编辑面回读为中性模型并写回该块的源码区间，随后立即重新解析渲染。
    /// <para>
    /// 写回自检不通过时**不退出编辑态**——用户可以直接修正内容，或按 Esc 放弃，
    /// 从而避免「看似提交成功、实际源码被改写成别的结构」。
    /// </para>
    /// </summary>
}
