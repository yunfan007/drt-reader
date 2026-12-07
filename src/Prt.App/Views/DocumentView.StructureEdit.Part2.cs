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
