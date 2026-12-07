using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Perisc.Safety;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 块选区（P2 块级完备）：把"块"变成**可选中、可整体操作**的一等对象。
//
// 口径（三条，都是 P2 的验收硬约束在选区上的落法）：
//   · 选区只记**源块引用**，视觉态画在块的已实现容器上——虚拟化下未实现的块等滚到再上色，
//     与"光标联动高亮"同一策略；源文本一变（任何写回都会重新解析）选区即作废，绝不留悬空引用。
//   · 交互：单击 = 单选、Ctrl = 加/减选、Shift = 从锚点连选、点空白 / Esc = 清空。
//   · 批量操作**先把区间算完，再一次性改文本**（一次选区替换 = 一步撤销）——
//     绝不"边删边解析"：那会让后一块的引用当场失效，删第二块时区间已经漂了。
public partial class DocumentView : UserControl
{
    /// <summary>当前选中的块（保持加入顺序；需要文档顺序时用 <see cref="OrderedSelection"/>）。</summary>
    private readonly List<PrtBlock> _selectedBlocks = new();

    /// <summary>Shift 连选的锚点（上一次单击的块）。</summary>
    private PrtBlock? _selectionAnchor;

    /// <summary>被选区底色覆盖过的容器及其原底色（清选区时还原）。</summary>
    private readonly List<(ContentControl Container, Brush? Original)> _selectionPainted = new();

    /// <summary>选区底色（比单击联动的临时高亮更实；两者可同时存在，选区优先）。</summary>
    private static readonly Brush BlockSelectionBrush = CreateBlockSelectionBrush();

    private static Brush CreateBlockSelectionBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(104, 0x09, 0x69, 0xDA));
        brush.Freeze();
        return brush;
    }

    /// <summary>当前选中的块（加入顺序）。</summary>
    internal IReadOnlyList<PrtBlock> SelectedBlocks => _selectedBlocks;

    /// <summary>选中的块数。</summary>
    internal int SelectedBlockCount => _selectedBlocks.Count;

    /// <summary>该块当前是否被选中。</summary>
    internal bool IsBlockSelected(PrtBlock block)
        => _selectedBlocks.Exists(candidate => ReferenceEquals(candidate, block));

    // ─────────────────────────────── 选区的建立与清除 ───────────────────────────────

    /// <summary>
    /// 按落点更新选区。<paramref name="add"/> = Ctrl 加/减选，<paramref name="range"/> = Shift 从锚点连选。
    /// </summary>
    internal void SelectBlockAt(PrtBlock block, bool add, bool range)
    {
        ArgumentNullException.ThrowIfNull(block);

        if (range && _selectionAnchor is { } anchor && TrySelectRange(anchor, block))
        {
            return;
        }

        if (add)
        {
            var index = _selectedBlocks.FindIndex(candidate => ReferenceEquals(candidate, block));
            if (index >= 0)
            {
                _selectedBlocks.RemoveAt(index);
            }
            else
            {
                _selectedBlocks.Add(block);
            }
        }
        else
        {
            _selectedBlocks.Clear();
            _selectedBlocks.Add(block);
        }

        _selectionAnchor = block;
        ReportSelection();
    }

    /// <summary>Shift 连选：把锚点到目标之间的块整段选上。目标与锚点不在同一棵树时返回 false。</summary>
    private bool TrySelectRange(PrtBlock anchor, PrtBlock target)
    {
        var ordered = FlattenedBlocks();
        var from = ordered.FindIndex(candidate => ReferenceEquals(candidate, anchor));
        var to = ordered.FindIndex(candidate => ReferenceEquals(candidate, target));
        if (from < 0 || to < 0)
        {
            return false;
        }

        var (low, high) = from <= to ? (from, to) : (to, from);
        _selectedBlocks.Clear();
        _selectedBlocks.AddRange(ordered.GetRange(low, high - low + 1));
        ReportSelection();
        return true;
    }

    /// <summary>清空选区（Esc / 点空白 / 源文本改变）。返回此前是否有选区。</summary>
    internal bool ClearBlockSelection(bool report = true)
    {
        if (_selectedBlocks.Count == 0)
        {
            return false;
        }

        var count = _selectedBlocks.Count;
        _selectedBlocks.Clear();
        _selectionAnchor = null;
        RestoreSelectionPaint();

        if (!report)
        {
            return true;
        }

        // 清掉选区底色后把"单击联动高亮"补回来：两个视觉态用的是同一个通道（容器底色），
        // 选区让位之后高亮不能跟着一起没了。
        if (_lastPreviewBlock is { } current && !IsEditingInPlace)
        {
            ApplyPreviewHighlight(current);
        }

        StatusMessage?.Invoke(this, Localizer.T("status.selection.cleared.count", count));
        return true;
    }

    /// <summary>把选区画到已实现的容器上；未实现的等滚到视口再补（与联动高亮同一策略）。</summary>
    private void PaintSelection()
    {
        RestoreSelectionPaint();

        foreach (var block in _selectedBlocks)
        {
            if (!TryGetContainerForBlock(block, out var container))
            {
                continue;
            }

            _selectionPainted.Add((container, container.Background));
            container.SetCurrentValue(BackgroundProperty, BlockSelectionBrush);
        }
    }

    private void RestoreSelectionPaint()
    {
        foreach (var (container, original) in _selectionPainted)
        {
            container.SetCurrentValue(BackgroundProperty, original ?? Brushes.Transparent);
        }

        _selectionPainted.Clear();
    }

    private void ReportSelection()
    {
        PaintSelection();

        var ordered = OrderedSelection();
        if (ordered.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.cleared"));
            return;
        }

        var what = ordered.Count == 1
            ? DescribeBlock(ordered[0])
            : Localizer.T("status.selection.many", ordered.Count, ordered[0].Line, BlockEndLine(ordered[^1]));

        StatusMessage?.Invoke(
            this,
            Localizer.T("status.selection.hint", what));
    }

    /// <summary>块的可读描述（类型 + 起始行）。</summary>
    private static string DescribeBlock(PrtBlock block)
        => Localizer.T("status.selection.describe", BlockPropertyCatalog.TitleOf(block), block.Line);

    private static int BlockEndLine(PrtBlock block) => block.EndLine >= block.Line ? block.EndLine : block.Line;

    /// <summary>按**文档顺序**返回选中的块（批量操作与描述都用它）。</summary>
    private List<PrtBlock> OrderedSelection()
    {
        var result = new List<PrtBlock>(_selectedBlocks.Count);
        foreach (var block in FlattenedBlocks())
        {
            if (_selectedBlocks.Exists(candidate => ReferenceEquals(candidate, block)))
            {
                result.Add(block);
            }
        }

        return result;
    }

    /// <summary>
    /// 文档顺序的全部块。走渲染器那份 <see cref="VirtualPreviewBuilder.ChildrenOf"/>——
    /// 用户看到的顺序就是它遍历出来的顺序，选区/连选/拖放都以它为准（不再造第三份块树遍历）。
    /// </summary>
    private List<PrtBlock> FlattenedBlocks()
    {
        var result = new List<PrtBlock>();
        if (Document is not { } document)
        {
            return result;
        }

        // 从**顶层块**开始铺平：ChildrenOf 不处理文档根（渲染器也是这么用的），
        // 从这里起步才与实际渲染出来的块序列一致。
        foreach (var block in document.Root.Children)
        {
            CollectBlocks(block, result);
        }

        return result;
    }

    private static void CollectBlocks(PrtBlock block, List<PrtBlock> target)
    {
        target.Add(block);
        foreach (var child in VirtualPreviewBuilder.ChildrenOf(block))
        {
            CollectBlocks(child, target);
        }
    }

    // ─────────────────────────────── 选区驱动的批量操作 ───────────────────────────────

    /// <summary>删除全部选中的块（连同各自子树）。一次编辑 = 一步撤销。</summary>
    internal bool DeleteSelectedBlocks()
    {
        var ordered = OrderedSelection();
        if (ordered.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.none"));
            return false;
        }

        var text = Editor.Text;
        var ranges = new List<(int Start, int End)>();
        foreach (var block in ordered)
        {
            if (TryGetBlockSourceSpan(block, out var start, out var end))
            {
                ranges.Add(BlockEdit.WidenDeleteRange(text, start, end));
            }
        }

        if (ranges.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.selection.norange"));
            return false;
        }

        return ApplyBatchText(RemoveRanges(text, ranges), Localizer.T("status.selection.deleted", ordered.Count));
    }

    /// <summary>把选中的块源码依次写进剪贴板（经 SRT，与源码栏同一收口）。</summary>
    internal bool CopySelectedBlocks()
    {
        var ordered = OrderedSelection();
        if (ordered.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.none"));
            return false;
        }

        var newline = Editor.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var parts = new List<string>(ordered.Count);
        foreach (var block in ordered)
        {
            if (BlockSourceText(block) is { } source)
            {
                parts.Add(source);
            }
        }

        if (parts.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.selection.nocopy"));
            return false;
        }

        if (!SafeRuntime.Device.SetClipboardText(string.Join(newline + newline, parts), Localizer.T("clip.copy.blocks")).Executed)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.clip.denied"));
            return false;
        }

        StatusMessage?.Invoke(this, Localizer.T("status.clip.copied.many", parts.Count));
        return true;
    }

    /// <summary>剪切选中的块：先写剪贴板，**成功之后**才删除。</summary>
    internal bool CutSelectedBlocks()
    {
        if (OrderedSelection().Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.none"));
            return false;
        }

        if (!CopySelectedBlocks())
        {
            return false;
        }

        return DeleteSelectedBlocks();
    }

    /// <summary>把剪贴板文本粘贴到选区**最后一块**之后（容器内则落在容器内）。</summary>
    internal bool PasteAfterSelectedBlocks()
    {
        var ordered = OrderedSelection();
        var target = ordered.Count > 0 ? ordered[^1] : _lastPreviewBlock;
        if (target is null || target.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.pastetarget"));
            return false;
        }

        return PasteAfterBlock(target);
    }

    /// <summary>
    /// 把 Shift 连选的多个**顶层普通段落**合并成一段（跨块选择合并）。
    /// <para>
    /// 只接受顶层段落：标题 / 列表 / 容器 / 结构块的合并会改变层级或语义，宁可不做也不猜。
    /// 合并方式是把各段源码用**一个空格**连接，保留每段自己的行内标记；一次整替换 = 一步撤销。
    /// </para>
    /// </summary>
    internal bool MergeSelectedBlocks()
    {
        var ordered = OrderedSelection();
        if (ordered.Count < 2)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.merge.selectionnone"));
            return false;
        }

        foreach (var block in ordered)
        {
            if (block is not ParagraphBlock
                || (TryFindParent(block, out var parent) && parent is not null))
            {
                StatusMessage?.Invoke(this, Localizer.T("reason.merge.selectionkind"));
                return false;
            }
        }

        var flattened = FlattenedBlocks();
        var positions = ordered
            .Select(block => flattened.FindIndex(candidate => ReferenceEquals(candidate, block)))
            .OrderBy(index => index)
            .ToList();
        if (positions[0] < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.selection.norange"));
            return false;
        }

        for (var i = 1; i < positions.Count; i++)
        {
            if (positions[i] != positions[i - 1] + 1)
            {
                StatusMessage?.Invoke(this, Localizer.T("reason.merge.selectionnotadjacent"));
                return false;
            }
        }

        var spans = new List<(int Start, int End)>();
        foreach (var block in ordered)
        {
            if (!TryGetBlockSourceSpan(block, out var start, out var end))
            {
                StatusMessage?.Invoke(this, Localizer.T("reason.merge.norange"));
                return false;
            }

            spans.Add((start, end));
        }

        spans.Sort((left, right) => left.Start.CompareTo(right.Start));
        var text = Editor.Text;
        var pieces = new List<string>(spans.Count);
        foreach (var (start, end) in spans)
        {
            pieces.Add(text[start..end].Trim());
        }

        var updated = string.Concat(
            text.AsSpan(0, spans[0].Start),
            string.Join(" ", pieces),
            text.AsSpan(spans[^1].End));
        return ApplyBatchText(updated, Localizer.T("status.merge.selection", ordered.Count));
    }

    /// <summary>就地提高 / 降低全部选中块的层级（每块各自整块缩进；一次编辑 = 一步撤销）。</summary>
    internal bool IndentSelectedBlocks(bool deeper)    {
        var ordered = OrderedSelection();
        if (ordered.Count == 0)
        {
            return false;
        }

        var text = Editor.Text;
        var edits = new List<(int Start, int End, string Text)>();
        foreach (var block in ordered)
        {
            if (!TryGetBlockSourceSpan(block, out var start, out var end))
            {
                continue;
            }

            edits.Add((start, end, BlockEdit.Indent(text.Substring(start, end - start), deeper)));
        }

        if (edits.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.selection.norange"));
            return false;
        }

        return ApplyBatchText(
            ReplaceRanges(text, edits),
            Localizer.T(deeper ? "status.selection.indented" : "status.selection.outdented"));
    }

    // ─────────────────────────────── 批量文本手术（一次撤销） ───────────────────────────────

    /// <summary>把重叠或相邻的区间并成一个，避免同一段文本被删两次（父子同时被选中时会遇到）。</summary>
    private static List<(int Start, int End)> MergeRanges(List<(int Start, int End)> ranges)
    {
        var merged = new List<(int Start, int End)>();
        foreach (var (start, end) in ranges.OrderBy(range => range.Start))
        {
            if (merged.Count > 0 && start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, end));
                continue;
            }

            merged.Add((start, end));
        }

        return merged;
    }

    private static string RemoveRanges(string text, List<(int Start, int End)> ranges)
    {
        var builder = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (var (start, end) in MergeRanges(ranges))
        {
            builder.Append(text, cursor, start - cursor);
            cursor = end;
        }

        builder.Append(text, cursor, text.Length - cursor);
        return builder.ToString();
    }

    private static string ReplaceRanges(string text, List<(int Start, int End, string Text)> edits)
    {
        var builder = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (var (start, end, replacement) in edits.OrderBy(edit => edit.Start))
        {
            if (start < cursor)
            {
                continue;   // 与上一处重叠：跳过（前一处已把这段换掉）
            }

            builder.Append(text, cursor, start - cursor).Append(replacement);
            cursor = end;
        }

        builder.Append(text, cursor, text.Length - cursor);
        return builder.ToString();
    }

    /// <summary>
    /// 一次性写入批量操作的结果文本：**一次选区替换 = 一步撤销**，随后立即重新解析。
    /// 重新解析会让所有源块引用失效，因此写完必须清空选区（不留悬空引用）。
    /// </summary>
    private bool ApplyBatchText(string updated, string statusMessage)
    {
        var text = Editor.Text;
        if (string.Equals(updated, text, StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.selection.unchanged"));
            return false;
        }

        // 整篇替换走 TextDocument.Replace，并把选区收到 0：
        // 若用「全选 + SelectedText」，撤销时 AvalonEdit 会把替换后的长选区还原到较短旧文上，
        // 偶发 offset 越界（0 <= offset <= 旧长度）。收窄选区后撤销只恢复插入点，不再越界。
        Editor.Document.Replace(0, text.Length, updated);
        Editor.Select(0, 0);
        ClearBlockSelection(report: false);
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, statusMessage);
        return true;
    }

    // ─────────────────────────────── 自检钩子 ───────────────────────────────

    /// <summary>自检用：等价于在预览里单击该块（Ctrl 加选 / Shift 连选可指定）。</summary>
    internal void SelectBlockForTest(PrtBlock block, bool add = false, bool range = false)
        => SelectBlockAt(block, add, range);

    /// <summary>自检用：等价于按 Esc / 点空白。</summary>
    internal bool ClearBlockSelectionForTest() => ClearBlockSelection();

    /// <summary>
    /// 窗口级快捷键在预览聚焦时按下 Tab / Shift+Tab 走的那条路：优先作用于**块选区**，
    /// 没有选区时退回"最后点击的块"（保持 P1 之前的行为）。
    /// </summary>
    internal bool TryIndentBlockSelection(bool deeper)
        => IndentSelectedBlocks(deeper) || TryIndentLastClickedBlock(deeper);
}
