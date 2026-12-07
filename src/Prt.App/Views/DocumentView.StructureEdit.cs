using System.Globalization;
using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 结构操作（DocumentView 的 partial）。
//
// 设计前提（需求 D-7）：回车＝块内换行，**不承担结构增删**；因此结构操作一律走显式入口
// （预览右键菜单的「结构操作」子菜单），而不是靠回车/退格。
//
// 实现策略：**按行改写**，不做整块重写。
// 表格行与列表条目的每一行都对应源码里的一个物理行（行号由解析器填在 TableRowData.Line /
// PrtNode.Line 上），所以增删行列、增删条目都归结为「插入 / 删除 / 重建某一行」——
// 边界（前后空行、嵌套围栏、其它行）因此天然不受影响，也不会牵连无关内容。
public partial class DocumentView : UserControl
{
    /// <summary>结构操作种类（自检驱动用；正常运行由右键菜单直接调用对应方法）。</summary>
    internal enum StructureOperation
    {
        InsertRowAbove,
        InsertRowBelow,
        InsertColumnLeft,
        InsertColumnRight,
        DeleteRow,
        DeleteColumn,
        DeleteTable,
        InsertItemAbove,
        InsertItemBelow,
        DeleteItem,
        InsertLayoutColumnLeft,
        InsertLayoutColumnRight,
        DeleteLayoutColumn,
        InsertTabBefore,
        InsertTabAfter,
        DeleteTab,
    }

    /// <summary>
    /// 自检用：设定右键落点并执行指定结构操作（等价于右键点击后再选菜单项）。
    /// </summary>
    internal void RunStructureOperationForTest(
        PrtBlock block,
        int rowIndex,
        int cellIndex,
        StructureOperation operation)
    {
        _lastPreviewCell = rowIndex >= 0 && cellIndex >= 0 ? new TableCellTarget(block, rowIndex, cellIndex) : null;
        _lastPreviewItem = block as ListItemBlock;
        _lastPreviewStructureContainer = block is ColumnBlock or TabBlock ? block : null;

        switch (operation)
        {
            case StructureOperation.InsertRowAbove: InsertTableRow(above: true); break;
            case StructureOperation.InsertRowBelow: InsertTableRow(above: false); break;
            case StructureOperation.InsertColumnLeft: InsertTableColumn(left: true); break;
            case StructureOperation.InsertColumnRight: InsertTableColumn(left: false); break;
            case StructureOperation.DeleteRow: DeleteTableRow(); break;
            case StructureOperation.DeleteColumn: DeleteTableColumn(); break;
            case StructureOperation.DeleteTable: DeleteTable(); break;
            case StructureOperation.InsertItemAbove: InsertListItem(above: true); break;
            case StructureOperation.InsertItemBelow: InsertListItem(above: false); break;
            case StructureOperation.DeleteItem: DeleteListItem(); break;
            case StructureOperation.InsertLayoutColumnLeft: InsertLayoutColumn(left: true); break;
            case StructureOperation.InsertLayoutColumnRight: InsertLayoutColumn(left: false); break;
            case StructureOperation.DeleteLayoutColumn: DeleteLayoutColumn(); break;
            case StructureOperation.InsertTabBefore: InsertLayoutTab(before: true); break;
            case StructureOperation.InsertTabAfter: InsertLayoutTab(before: false); break;
            default: DeleteLayoutTab(); break;
        }
    }

    // ─────────────────────────────── 表格结构 ───────────────────────────────

    /// <summary>在目标行上方 / 下方插入一行（列数取表格列数，内容留空）。</summary>
    private void InsertTableRow(bool above)
    {
        if (!TryGetStructureTable(out _, out var rows, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var target = _lastPreviewCell!;
        if (target.RowIndex < 0 || target.RowIndex >= rows.Count)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.struct.rowindex"));
            return;
        }

        var anchorLine = rows[target.RowIndex].Line;
        var columnCount = Math.Max(1, rows.Max(row => row.Cells.Count));
        // 注意：不能用 new string[n]——数组元素是 null，后续 Trim() 会空引用。
        var newLine = BuildTableRowLine(Enumerable.Repeat(string.Empty, columnCount).ToArray());

        // 「上方」＝插到该行之前，即插到「上一行之后」；首行则插到文档最前。
        if (!TryInsertLineAfter(above ? anchorLine - 1 : anchorLine, newLine, out var insertReason))
        {
            StatusMessage?.Invoke(this, insertReason);
            return;
        }

        AfterStructureEdit(above ? Localizer.T("status.struct.rowinserted.above") : Localizer.T("status.struct.rowinserted.below"));
    }

    /// <summary>删除目标行（连同它所在的整行源码）。</summary>
    private void DeleteTableRow()
    {
        if (!TryGetStructureTable(out _, out var rows, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        if (rows.Count <= 1)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.struct.onerow"));
            return;
        }

        if (!TryRemoveLine(rows[_lastPreviewCell!.RowIndex].Line, out var removeReason))
        {
            StatusMessage?.Invoke(this, removeReason);
            return;
        }

        AfterStructureEdit(Localizer.T("status.struct.rowdeleted"));
    }

    /// <summary>在目标列左侧 / 右侧插入一列（含合并的表同样可插：合并标记格原样保留）。</summary>
    private void InsertTableColumn(bool left)
    {
        if (!TryGetStructureTable(out var tableBlock, out var rows, out var reason, allowMergedCells: true))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var target = _lastPreviewCell!;
        var columnIndex = left ? target.CellIndex : target.CellIndex + 1;
        if (!TryRewriteTableColumns(tableBlock, rows, columnIndex, insert: true, out var editReason))
        {
            StatusMessage?.Invoke(this, editReason);
            return;
        }

        AfterStructureEdit(left ? Localizer.T("status.struct.colinserted.left") : Localizer.T("status.struct.colinserted.right"));
    }

    /// <summary>删除目标列（含合并的表同样可删）。</summary>
    private void DeleteTableColumn()
    {
        if (!TryGetStructureTable(out var tableBlock, out var rows, out var reason, allowMergedCells: true))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var columnCount = TableColumnCount(rows);
        if (columnCount <= 1)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.struct.onecol"));
            return;
        }

        if (!TryRewriteTableColumns(tableBlock, rows, _lastPreviewCell!.CellIndex, insert: false, out var editReason))
        {
            StatusMessage?.Invoke(this, editReason);
            return;
        }

        AfterStructureEdit(Localizer.T("status.struct.coldeleted"));
    }

    /// <summary>删除整张表（表格块占用的全部源码行）。</summary>
    private void DeleteTable()
    {
        if (_lastPreviewCell is not { } target)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.struct.needcell"));
            return;
        }

        if (!TryRemoveLineRange(target.TableBlock.Line, target.TableBlock.EndLine, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        AfterStructureEdit(Localizer.T("status.struct.tabledeleted"));
    }

    /// <summary>表格结构操作的前置校验：必须有目标单元格，且表格不含合并。</summary>
    private bool TryGetStructureTable(out PrtBlock tableBlock, out List<TableRowData> rows, out string reason)
        => TryGetStructureTable(out tableBlock, out rows, out reason, allowMergedCells: false);

    /// <summary>
    /// 表格结构操作的前置校验。
    /// <para>
    /// <paramref name="allowMergedCells"/> = true 用于**增删列**这类纯区间操作：它们按源码分段整体重建该行，
    /// 合并标记格（`++` / `^^`）原样保留，因此含合并的表同样安全——只是要求模型格与源码分段
    /// **一一对应**（<see cref="TableRowData.MatchesSource"/>，由解析器给出的每格区间保证），
    /// 否则行被补齐 / 截断过，按逻辑格下标改源码就会错位。
    /// </para>
    /// </summary>
    private bool TryGetStructureTable(
        out PrtBlock tableBlock,
        out List<TableRowData> rows,
        out string reason,
        bool allowMergedCells)
    {
        tableBlock = null!;
        rows = new List<TableRowData>();
        reason = string.Empty;

        var target = _lastPreviewCell;
        if (target is null)
        {
            reason = Localizer.T("status.struct.needcell");
            return false;
        }

        if (!TryGetTableRowsCore(target.TableBlock, out rows, out reason))
        {
            return false;
        }

        if (!allowMergedCells)
        {
            var model = target.TableBlock switch
            {
                PipeTableBlock pipe => pipe.Table,
                TableBlock table => table.Table,
                _ => null,
            };

            if (model is null || !VirtualPreviewBuilder.SupportsCellEditing(model))
            {
                reason = Localizer.T("reason.struct.mergedrow");
                return false;
            }
        }
        else
        {
            var mismatched = rows.Find(row => !row.MatchesSource);
            if (mismatched is not null)
            {
                reason = Localizer.T("reason.struct.mismatchline", mismatched.Line);
                return false;
            }
        }

        tableBlock = target.TableBlock;
        return true;
    }

    /// <summary>
    /// 在每一行（含对齐分隔行）的同一位置插入或移除一格，从而增删一整列。
    /// <para>
    /// 自下而上改写：改写靠上的行会改变靠下行在文本中的偏移，
    /// 自下而上则每次取偏移时上面的行都还没动，偏移始终有效。
    /// </para>
    /// </summary>
    private bool TryRewriteTableColumns(
        PrtBlock tableBlock,
        List<TableRowData> rows,
        int columnIndex,
        bool insert,
        out string reason)
    {
        reason = string.Empty;

        var columnCount = TableColumnCount(rows);
        var targets = new SortedSet<int>();
        foreach (var row in rows)
        {
            targets.Add(row.Line);
        }

        // 对齐分隔行不是数据行（不在 rows 里），但列数必须同步增减，否则整张表会错列。
        for (var line = tableBlock.Line; line <= tableBlock.EndLine; line++)
        {
            if (!TryGetLineText(line, out var lineText))
            {
                continue;
            }

            if (IsTableSeparatorLine(lineText))
            {
                targets.Add(line);
            }
        }

        var edits = new List<(int Line, string Text)>();
        foreach (var line in targets)
        {
            if (!TryGetLineText(line, out var lineText))
            {
                continue;
            }

            var segments = SplitTableRowSegments(lineText, out _);
            if (segments.Count != columnCount)
            {
                // 列数以**映射层的分段数**为准（P3）：模型格数在"行被补齐 / 多余分段被忽略"时会与源码不一致，
                // 所以这里报的是"这一行的分段数与表列数不符"，而不是含糊的"可能含合并"。
                reason = Localizer.T("reason.struct.segcount", line, segments.Count, columnCount);
                return false;
            }

            var cells = segments.Select(segment => segment.Trim()).ToList();
            if (insert)
            {
                cells.Insert(Math.Clamp(columnIndex, 0, cells.Count), string.Empty);
            }
            else if (columnIndex >= 0 && columnIndex < cells.Count)
            {
                cells.RemoveAt(columnIndex);
            }
            else
            {
                reason = Localizer.T("reason.struct.colindex");
                return false;
            }

            edits.Add((line, IsTableSeparatorLine(lineText)
                ? BuildTableSeparatorLine(cells)
                : BuildTableRowLine(cells)));
        }

        if (edits.Count == 0)
        {
            reason = Localizer.T("reason.struct.nosourceline");
            return false;
        }

        // **一次性写入**：增删列要改多行（每行一格），若逐行赋 SelectedText 就成了多个撤销条目——
        // "一次操作 = 一步撤销"会被破坏（P6 的一次编辑 = 一步用例正是这么抓到的）。
        // 这里先把各行改写落到文本副本上，再做一次选区替换。
        var text = Editor.Text;
        var updated = text;
        edits.Sort((a, b) => b.Line.CompareTo(a.Line));
        foreach (var (line, lineText) in edits)
        {
            var (lineStart, lineLength) = GetLineSpan(text, line);
            if (lineStart < 0 || lineStart + lineLength > updated.Length)
            {
                continue;
            }

            updated = string.Concat(
                updated.AsSpan(0, lineStart),
                lineText,
                updated.AsSpan(lineStart + lineLength));
        }

        return ApplyBatchText(updated, Localizer.T("status.struct.colrewritten"));
    }

    // ─────────────────────────────── 列表条目 ───────────────────────────────

    /// <summary>在目标条目上方 / 下方插入一个同类型列表条目（AST 权威路径）。</summary>
    private void InsertListItem(bool above)
    {
        if (_lastPreviewItem is not { } target)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.struct.needitem"));
            return;
        }

        if (Document is not { } document ||
            !TryLocateListItem(document.Root, target, out var list, out var index))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.struct.itemlocate"));
            return;
        }

        var template = list.Items.Count > 0 ? list.Items[0] : target;
        var replacement = new ListItemBlock
        {
            IsTask = template.IsTask,
            IsChecked = false,
        };
        replacement.Inlines.Add(new TextInline(Localizer.T("content.newitem")));

        ApplyAstEdit(_ => list.Items.Insert(above ? index : index + 1, replacement),
            above ? Localizer.T("status.struct.iteminserted.above") : Localizer.T("status.struct.iteminserted.below"));
    }

    /// <summary>删除目标列表条目（连同它的整棵子树，AST 权威路径）。</summary>
    private void DeleteListItem()
    {
        if (_lastPreviewItem is not { } target)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.struct.needitem"));
            return;
        }

        if (Document is not { } document ||
            !TryLocateListItem(document.Root, target, out var list, out var index))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.struct.itemlocate"));
            return;
        }

        ApplyAstEdit(doc => list.Items.RemoveAt(index), Localizer.T("status.struct.itemdeleted"));
    }

    /// <summary>
    /// 在整棵块树上查找包含 <paramref name="target"/> 的 <see cref="ListBlock"/> 及其中的下标。
    /// <para>Prt.App 无法访问 Core 内部的 <c>PrtTree</c>，这里做一份轻量递归查找。</para>
    /// </summary>
    private static bool TryLocateListItem(PrtBlock root, ListItemBlock target, out ListBlock list, out int index)
    {
        list = null!;
        index = -1;

        foreach (var child in DirectChildren(root))
        {
            if (child is ListBlock candidate)
            {
                var at = candidate.Items.IndexOf(target);
                if (at >= 0)
                {
                    list = candidate;
                    index = at;
                    return true;
                }
            }

            if (TryLocateListItem(child, target, out var innerList, out var innerIndex))
            {
                list = innerList;
                index = innerIndex;
                return true;
            }
        }

        return false;
    }

    /// <summary>取一块的直接子块（与本渲染所需的容器展开一致）。</summary>
    private static IEnumerable<PrtBlock> DirectChildren(PrtBlock block)
    {
        switch (block)
        {
            case DocumentBlock d:
                foreach (var c in d.Children) yield return c;
                break;
            case QuoteBlock q:
                foreach (var c in q.Children) yield return c;
                break;
            case SemanticBlock s:
                foreach (var c in s.Children) yield return c;
                break;
            case SummaryBlock sm:
                foreach (var c in sm.Children) yield return c;
                break;
            case SectionBlock sec:
                foreach (var c in sec.Children) yield return c;
                break;
            case TextStyleBlock t:
                foreach (var c in t.Children) yield return c;
                break;
            case AlignBlock a:
                foreach (var c in a.Children) yield return c;
                break;
            case FigureBlock f:
                foreach (var c in f.Children) yield return c;
                break;
            case LayoutBlock l:
                foreach (var c in l.Children) yield return c;
                foreach (var col in l.ColumnItems) yield return col;
                foreach (var tab in l.TabItems) yield return tab;
                break;
            case ColumnBlock col:
                foreach (var c in col.Children) yield return c;
                break;
            case TabBlock tab:
                foreach (var c in tab.Children) yield return c;
                break;
            case ListBlock list:
                foreach (var item in list.Items) yield return item;
                break;
            case ListItemBlock item:
                foreach (var c in item.Children) yield return c;
                break;
        }
    }

    /// <summary>取列表条目的标记前缀（缩进 + 标记 + 任务框），用于生成同类型的新条目。</summary>
    private bool TryGetListMarkerPrefix(int lineNumber, out string prefix, out string reason)
    {
        prefix = string.Empty;
        reason = string.Empty;

        if (!TryGetLineText(Math.Max(1, lineNumber), out var line))
        {
            reason = Localizer.T("reason.struct.itemline");
            return false;
        }

        var contentStart = SkipListMarker(line, 0);
        if (contentStart <= 0 || contentStart >= line.Length)
        {
            reason = Localizer.T("reason.struct.itemmarker");
            return false;
        }

        prefix = line[..contentStart];
        return true;
    }

    // ─────────────────────────────── 布局：分栏 / 标签页 ───────────────────────────────

    /// <summary>在目标栏左侧 / 右侧插入一栏，并同步布局块头的 `cols=` 参数。</summary>
}
