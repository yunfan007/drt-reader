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
    private void InsertLayoutColumn(bool left)
    {
        if (!TryGetLayoutContainer(out ColumnBlock column, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var layout = FindOwningLayout(column);
        var text = "::: column" + Newline + Localizer.T("content.newcolumn") + Newline + "::: end column";
        if (!TryInsertLineAfter(left ? column.Line - 1 : column.EndLine, text, out var insertReason))
        {
            StatusMessage?.Invoke(this, insertReason);
            return;
        }

        if (layout is not null && !TryAdjustLayoutColumnCount(layout, 1, out var adjustReason))
        {
            StatusMessage?.Invoke(this, adjustReason);
            return;
        }

        AfterStructureEdit(left ? Localizer.T("status.struct.layoutcol.left") : Localizer.T("status.struct.layoutcol.right"));
    }

    /// <summary>删除目标栏（连同 `::: column … ::: end column` 整段）。</summary>
    private void DeleteLayoutColumn()
    {
        if (!TryGetLayoutContainer(out ColumnBlock column, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var layout = FindOwningLayout(column);
        if (layout is not null && layout.ColumnItems.Count <= 1)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.struct.onecolumn"));
            return;
        }

        if (!TryRemoveLineRange(column.Line, column.EndLine, out var removeReason))
        {
            StatusMessage?.Invoke(this, removeReason);
            return;
        }

        if (layout is not null && !TryAdjustLayoutColumnCount(layout, -1, out var adjustReason))
        {
            StatusMessage?.Invoke(this, adjustReason);
            return;
        }

        AfterStructureEdit(Localizer.T("status.struct.layoutcol.deleted"));
    }

    /// <summary>在目标页签之前 / 之后插入一个标签页。</summary>
    private void InsertLayoutTab(bool before)
    {
        if (!TryGetLayoutContainer(out TabBlock tab, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        var text = "::: tab name=\"" + Localizer.T("content.newtab") + "\"" + Newline + Localizer.T("content.newtab") + Newline + "::: end tab";
        if (!TryInsertLineAfter(before ? tab.Line - 1 : tab.EndLine, text, out var insertReason))
        {
            StatusMessage?.Invoke(this, insertReason);
            return;
        }

        AfterStructureEdit(before ? Localizer.T("status.struct.tabinserted.before") : Localizer.T("status.struct.tabinserted.after"));
    }

    /// <summary>删除目标标签页（连同 `::: tab … ::: end tab` 整段）。</summary>
    private void DeleteLayoutTab()
    {
        if (!TryGetLayoutContainer(out TabBlock tab, out var reason))
        {
            StatusMessage?.Invoke(this, reason);
            return;
        }

        if (!TryRemoveLineRange(tab.Line, tab.EndLine, out var removeReason))
        {
            StatusMessage?.Invoke(this, removeReason);
            return;
        }

        AfterStructureEdit(Localizer.T("status.struct.tabdeleted"));
    }

    /// <summary>布局结构操作的前置校验：右键落点必须落在一栏 / 一个页签内。</summary>
    private bool TryGetLayoutContainer<T>(out T container, out string reason) where T : PrtBlock
    {
        container = null!;
        reason = string.Empty;

        if (_lastPreviewStructureContainer is T typed)
        {
            container = typed;
            return true;
        }

        reason = Localizer.T("reason.struct.needlayout");
        return false;
    }

    /// <summary>
    /// 查找到包含指定栏的布局块。
    /// <para>源码树没有父指针，只能按树查；子块枚举复用渲染侧的同一份实现，避免两处规则走偏。</para>
    /// </summary>
    private LayoutBlock? FindOwningLayout(ColumnBlock column)
    {
        if (Document is null)
        {
            return null;
        }

        var stack = new Stack<PrtBlock>();
        foreach (var child in Document.Root.Children)
        {
            stack.Push(child);
        }

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is LayoutBlock layout && layout.ColumnItems.Contains(column))
            {
                return layout;
            }

            foreach (var next in VirtualPreviewBuilder.ChildrenOf(current))
            {
                stack.Push(next);
            }
        }

        return null;
    }

    /// <summary>
    /// 调整布局块头的 `cols=` 参数。
    /// <para>
    /// 渲染的栏数由**实际的栏数**决定，`cols=` 只是源码里声明的意图；因此未声明时不动它，
    /// 声明了则同步增减，避免源码与实际结构不一致。
    /// </para>
    /// </summary>
    private bool TryAdjustLayoutColumnCount(LayoutBlock layout, int delta, out string reason)
    {
        reason = string.Empty;

        var lineNumber = Math.Max(1, layout.Line);
        if (!TryGetLineText(lineNumber, out var line))
        {
            reason = Localizer.T("reason.struct.layouthead");
            return false;
        }

        var index = line.IndexOf("cols=", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return true;
        }

        var valueStart = index + 5;
        var valueEnd = valueStart;
        while (valueEnd < line.Length && char.IsAsciiDigit(line[valueEnd]))
        {
            valueEnd++;
        }

        if (valueEnd == valueStart
            || !int.TryParse(line[valueStart..valueEnd], NumberStyles.Integer, CultureInfo.InvariantCulture, out var current))
        {
            reason = Localizer.T("reason.struct.colsparam");
            return false;
        }

        var updated = Math.Max(1, current + delta).ToString(CultureInfo.InvariantCulture);
        var (lineStart, _) = GetLineSpan(Editor.Text, lineNumber);
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.struct.layouthead");
            return false;
        }

        Editor.Select(lineStart + valueStart, valueEnd - valueStart);
        Editor.SelectedText = updated;
        return true;
    }

    // ─────────────────────────────── 行级改写原语 ───────────────────────────────

    /// <summary>
    /// 在指定行之后插入一行；<paramref name="lineNumber"/> 传 0 表示插到文档最前。
    /// </summary>
    private bool TryInsertLineAfter(int lineNumber, string newLineText, out string reason)
    {
        reason = string.Empty;
        var text = Editor.Text;

        int insertAt;
        string insertion;
        if (lineNumber <= 0)
        {
            insertAt = 0;
            insertion = newLineText + Newline;
        }
        else
        {
            var (lineStart, lineLength) = GetLineSpan(text, lineNumber);
            if (lineStart < 0)
            {
                reason = Localizer.T("reason.struct.insertline");
                return false;
            }

            insertAt = lineStart + lineLength;
            insertion = Newline + newLineText;
        }

        Editor.Select(insertAt, 0);
        Editor.SelectedText = insertion;
        return true;
    }

    /// <summary>删除指定行。</summary>
    private bool TryRemoveLine(int lineNumber, out string reason)
        => TryRemoveLineRange(lineNumber, lineNumber, out reason);

    /// <summary>
    /// 删除一段连续的行（连同换行）。末行时改吞它前面的换行，避免留下空行。
    /// </summary>
    private bool TryRemoveLineRange(int firstLine, int lastLine, out string reason)
    {
        reason = string.Empty;
        var text = Editor.Text;

        if (firstLine <= 0 || lastLine < firstLine)
        {
            reason = Localizer.T("reason.struct.rangeinvalid");
            return false;
        }

        var (firstStart, _) = GetLineSpan(text, firstLine);
        var (lastStart, lastLength) = GetLineSpan(text, lastLine);
        if (firstStart < 0 || lastStart < 0)
        {
            reason = Localizer.T("reason.struct.blockline");
            return false;
        }

        var removeFrom = firstStart;
        var removeTo = lastStart + lastLength;

        if (removeTo >= text.Length)
        {
            if (removeFrom > 0)
            {
                removeFrom--;
            }
        }
        else
        {
            var (nextStart, _) = GetLineSpan(text, lastLine + 1);
            if (nextStart >= 0)
            {
                removeTo = nextStart;
            }
        }

        if (removeTo <= removeFrom)
        {
            reason = Localizer.T("reason.struct.emptyspan");
            return false;
        }

        Editor.Select(removeFrom, removeTo - removeFrom);
        Editor.SelectedText = string.Empty;
        return true;
    }

    /// <summary>取某行的文本（不含行尾换行）；越界返回 false。</summary>
    private bool TryGetLineText(int lineNumber, out string lineText)
    {
        lineText = string.Empty;
        if (lineNumber <= 0)
        {
            return false;
        }

        var (lineStart, lineLength) = GetLineSpan(Editor.Text, lineNumber);
        if (lineStart < 0)
        {
            return false;
        }

        lineText = Editor.Text.Substring(lineStart, lineLength);
        return true;
    }

    // ─────────────────────────────── 表格行的生成与识别 ───────────────────────────────

    /// <summary>
    /// 表格列数：取**映射层记录的分段数**（<see cref="TableRowData.SourceCellCount"/>）与模型格数的较大者。
    /// <para>
    /// 只看模型格数在"行被补齐"时会算小（补齐前的真实分段更多），在"多余分段被忽略"时会算大，
    /// 两种都会让"段数 == 列数"的判断失真——映射层给的是事实值。
    /// </para>
    /// </summary>
    private static int TableColumnCount(IReadOnlyList<TableRowData> rows)
    {
        var count = 1;
        foreach (var row in rows)
        {
            count = Math.Max(count, Math.Max(row.SourceCellCount, row.Cells.Count));
        }

        return count;
    }

    /// <summary>行首竖线 + 每格「空格 内容 空格」+ 竖线：与常规写法一致，重建结果确定。</summary>
    private static string BuildTableRowLine(IReadOnlyList<string> cells)
    {
        var builder = new StringBuilder("|");
        foreach (var cell in cells)
        {
            builder.Append(' ').Append(cell.Trim()).Append(" |");
        }

        return builder.ToString();
    }

    /// <summary>重建对齐分隔行：保持各列原有的 `:--` / `:-:` / `--:`，空格列补默认左对齐。</summary>
    private static string BuildTableSeparatorLine(IReadOnlyList<string> cells)
    {
        var builder = new StringBuilder("|");
        foreach (var cell in cells)
        {
            var trimmed = cell.Trim();
            builder.Append(' ').Append(trimmed.Length == 0 ? ":--" : trimmed).Append(" |");
        }

        return builder.ToString();
    }

    /// <summary>
    /// 是否为对齐分隔行（`| :--- | ---: |`）：它不是数据行，但列数必须与数据行同步。
    /// <para>判定与解析器一致——每一格都是「可选的冒号 + 若干连字符 + 可选的冒号」。</para>
    /// </summary>
    private static bool IsTableSeparatorLine(string lineText)
    {
        var trimmedLine = lineText.Trim();
        if (trimmedLine.Length == 0 || !trimmedLine.StartsWith('|'))
        {
            return false;
        }

        var segments = SplitTableRowSegments(lineText, out _);
        if (segments.Count == 0)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            var cell = segment.Trim().Trim(':');
            if (cell.Length == 0)
            {
                return false;
            }

            foreach (var c in cell)
            {
                if (c != '-')
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>当前文档使用的换行符（与源码保持一致，不产生混行尾）。</summary>
    private string Newline => Editor.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    /// <summary>结构操作后的统一收尾：立即重解析重刷（不等防抖）。</summary>
    private void AfterStructureEdit(string message)
    {
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, message);
    }
}
