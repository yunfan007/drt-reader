using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P2 余项（⑧ 预览内拖放重排）：
//   · **移动**是一次文本手术（剪下源块区间 → 按落点补前缀插回），一次编辑 = 一步撤销；
//   · 鼠标管线（DoDragDrop / DragOver / Drop）只做"落点解析 + 调用"这一层薄封装，
//     真正的语义都在可自检的 MoveBlockTo 里——拖放事件在无头自检里造不出来，
//     所以不能让逻辑藏在事件处理里。
//   · 拒绝口径：拖到自己身上、拖进自己的子树、落点非容器——都要给出原因。
public partial class DocumentView : UserControl
{
    /// <summary>拖放携带的数据格式：**源块所在行号**（块对象在重解析后会失效，行号不会）。</summary>
    private const string BlockMoveFormat = "Prt.BlockMove.Line";

    /// <summary>超过这个像素位移才算拖动（避免把"点一下"当成拖拽）。</summary>
    private const double DragThreshold = 6d;

    private Point _dragOrigin;
    private bool _dragCandidate;

    /// <summary>
    /// 这一次「按下—抬起」已经变成拖动换位了，抬起时不要再当成"单击进入编辑"。
    /// 在按下时复位（而不是抬起时复位）：拖放期间抬起事件不一定派发得到，靠抬起复位会漏一次。
    /// </summary>
    private bool _dragSuppressClick;

    /// <summary>拖放进行中（编辑面的提交要避开它：拖放中提交会把半截状态写进文档）。</summary>
    private bool _dragInProgress;

    /// <summary>
    /// 把 <paramref name="source"/> 整块移动到 <paramref name="target"/> 的上方 / 下方 / 内部。
    /// </summary>
    internal bool MoveBlockTo(PrtBlock source, PrtBlock target, BlockDropPlacement placement, out string reason)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        reason = string.Empty;

        if (ReferenceEquals(source, target))
        {
            reason = Localizer.T("reason.drag.self");
            return false;
        }

        if (IsDescendantOf(target, source))
        {
            reason = Localizer.T("reason.drag.selfsubtree");
            return false;
        }

        var text = Editor.Text;
        if (!TryGetBlockSourceSpan(source, out var start, out var end))
        {
            reason = Localizer.T("reason.drag.norange");
            return false;
        }

        // 剪下源块（连同相邻换行，避免留下空行），与删除同口径。
        var (removeStart, removeEnd) = BlockEdit.WidenDeleteRange(text, start, end);
        var moved = text[removeStart..removeEnd].TrimEnd('\r', '\n');
        if (moved.Length == 0)
        {
            reason = Localizer.T("reason.drag.emptysource");
            return false;
        }

        if (!TryResolveDropPoint(target, placement, out var insertAt, out var prefix, out reason))
        {
            return false;
        }

        // 先剪后插：落点在源区间之后时要减去被剪掉的长度；落在源区间内部则说明拖错了地方。
        if (insertAt >= removeEnd)
        {
            insertAt -= removeEnd - removeStart;
        }
        else if (insertAt > removeStart)
        {
            reason = Localizer.T("reason.drag.inside");
            return false;
        }

        // 块与块之间要留**空行**（PRT 里相邻两行同属一段，直接贴上去会跟邻居并成一段）；
        // 但列表条目例外——空行会结束列表（解析器遇到空行即停止收集续行），所以条目之间只换行。
        // 落点前面若本来就有空行（比如"某块下方"落点前的那行空行），就不再补一个，否则会叠出两个空行。
        var blankLine = target is not ListItemBlock;
        var lead = blankLine && insertAt > 0 && !HasBlankLineBefore(text, insertAt) ? Newline : string.Empty;
        var trail = blankLine && placement != BlockDropPlacement.Inside ? Newline + Newline : Newline;

        var body = PrefixLines(moved, prefix, Newline);
        var inserted = lead + body + trail;

        // 落点在文末时不要留尾随空行。
        if (insertAt >= removeEnd && removeEnd - removeStart + insertAt >= text.Length)
        {
            inserted = lead + body + Newline;
        }

        var updated = text.Remove(removeStart, removeEnd - removeStart).Insert(insertAt, inserted);
        return ApplyBatchText(updated, Localizer.T("status.drag.moved"));
    }

    /// <summary>插入点之前是否已经是一个空行（用**原始文本**判定：插入点就取自原始文本）。</summary>
    private static bool HasBlankLineBefore(string text, int index)
    {
        var cursor = index;
        var newlines = 0;
        while (cursor > 0 && text[cursor - 1] is '\n' or '\r')
        {
            if (text[cursor - 1] == '\n')
            {
                newlines++;
            }

            cursor--;
        }

        return newlines >= 2;
    }

    /// <summary>按落点算出插入位置与逐行前缀。</summary>
    private bool TryResolveDropPoint(
        PrtBlock target,
        BlockDropPlacement placement,
        out int insertAt,
        out string prefix,
        out string reason)
    {
        insertAt = 0;
        prefix = string.Empty;
        reason = string.Empty;

        if (target.Line <= 0)
        {
            reason = Localizer.T("reason.drag.notargetline");
            return false;
        }

        switch (placement)
        {
            case BlockDropPlacement.Before:
            {
                var (lineStart, _) = GetLineSpan(Editor.Text, target.Line);
                if (lineStart < 0)
                {
                    reason = Localizer.T("reason.drag.targetline");
                    return false;
                }

                insertAt = lineStart;
                prefix = PrefixOfLine(target.Line);
                return true;
            }

            case BlockDropPlacement.After:
            {
                if (!TryGetBlockSourceSpan(target, out _, out var targetEnd))
                {
                    reason = Localizer.T("reason.drag.targetrange");
                    return false;
                }

                insertAt = SkipNewlines(Editor.Text, targetEnd);
                prefix = PrefixOfLine(target.Line);
                return true;
            }

            default:
            {
                if (target is ListItemBlock item)
                {
                    return TryResolveListItemChildInsert(item, out insertAt, out prefix, out reason);
                }

                if (!IsFencedContainer(target))
                {
                    reason = Localizer.T("reason.drag.notcontainer", BlockPropertyCatalog.TitleOf(target));
                    return false;
                }

                return TryResolveContainerEnd(target, out insertAt, out prefix, out reason);
            }
        }
    }

    /// <summary><paramref name="candidate"/> 是否位于 <paramref name="ancestor"/> 的子树里。</summary>
    private static bool IsDescendantOf(PrtBlock candidate, PrtBlock ancestor)
    {
        foreach (var child in Rendering.VirtualPreviewBuilder.ChildrenOf(ancestor))
        {
            if (ReferenceEquals(child, candidate) || IsDescendantOf(candidate, child))
            {
                return true;
            }
        }

        return false;
    }

    // ─────────────────────────────── 鼠标管线（薄层） ───────────────────────────────

    /// <summary>左键按下：记下起点，准备判断"这是拖动还是点击"。</summary>
    private void OnPreviewMouseDownForDrag(object sender, MouseButtonEventArgs e)
    {
        // 新的一次按下 = 新的一次交互：先把"上次是拖动"的标记清掉。
        _dragSuppressClick = false;

        if (e.ChangedButton != MouseButton.Left || IsEditingInPlace)
        {
            _dragCandidate = false;
            return;
        }

        _dragOrigin = e.GetPosition(Preview);
        _dragCandidate = true;
    }

    /// <summary>左键按住并移动超过阈值：开始拖放（携带源块行号）。</summary>
    private void OnPreviewMouseMoveForDrag(object sender, MouseEventArgs e)
    {
        if (!_dragCandidate || e.LeftButton != MouseButtonState.Pressed || _selectedBlocks.Count == 0)
        {
            return;
        }

        var position = e.GetPosition(Preview);
        if (Math.Abs(position.X - _dragOrigin.X) < DragThreshold
            && Math.Abs(position.Y - _dragOrigin.Y) < DragThreshold)
        {
            return;
        }

        var source = OrderedSelection()[0];
        if (source.Line <= 0)
        {
            return;
        }

        _dragCandidate = false;
        _dragInProgress = true;
        _dragSuppressClick = true;

        try
        {
            var payload = new DataObject(BlockMoveFormat, source.Line.ToString(System.Globalization.CultureInfo.InvariantCulture));
            DragDrop.DoDragDrop(Preview, payload, DragDropEffects.Move);
        }
        finally
        {
            _dragInProgress = false;
        }
    }

    /// <summary>拖动经过：按落点给出"能不能放"的反馈。</summary>
    private void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;

        if (!e.Data.GetDataPresent(BlockMoveFormat)
            || e.OriginalSource is not DependencyObject source
            || !Preview.TryGetBlockAt(source, out var target))
        {
            return;
        }

        var placement = ResolveDropPlacement(target, e.GetPosition(Preview), source);
        if (placement is null)
        {
            return;
        }

        e.Effects = DragDropEffects.Move;
        ApplyPreviewHighlight(target);
    }

    /// <summary>放下：按落点执行移动（失败时给出原因，绝不动源码）。</summary>
    private void OnPreviewDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;

        if (!e.Data.GetDataPresent(BlockMoveFormat)
            || e.Data.GetData(BlockMoveFormat) is not string lineText
            || !int.TryParse(lineText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sourceLine)
            || e.OriginalSource is not DependencyObject source
            || !Preview.TryGetBlockAt(source, out var target))
        {
            return;
        }

        var origin = FindBlockByLine(sourceLine);
        if (origin is null)
        {
            ReportWriteRefused(Localizer.T("reason.drag.stale"));
            return;
        }

        var placement = ResolveDropPlacement(target, e.GetPosition(Preview), source);
        if (placement is null)
        {
            ReportWriteRefused(Localizer.T("reason.drag.noplace"));
            return;
        }

        if (!MoveBlockTo(origin, target, placement.Value, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }

    /// <summary>
    /// 由落点的**纵向位置**决定放置方式：块的上 1/4 放上方、下 1/4 放下方，
    /// 中间一半在目标能装块时视为"放进内部"，否则按上 / 下就近判定。
    /// </summary>
    private static BlockDropPlacement? ResolveDropPlacement(PrtBlock target, Point position, DependencyObject source)
    {
        if (target.Line <= 0)
        {
            return null;
        }

        var element = FindElementFor(source);
        var height = element?.ActualHeight ?? 0d;
        var relative = height > 0 ? (position.Y - GetElementTop(element!)) / height : 0.5d;
        var canHold = target is ListItemBlock || IsFencedContainer(target);

        if (canHold && relative is > 0.25 and < 0.75)
        {
            return BlockDropPlacement.Inside;
        }

        return relative < 0.5 ? BlockDropPlacement.Before : BlockDropPlacement.After;
    }

    /// <summary>元素在预览坐标系里的顶端（元素被虚拟化回收时退回 0，不至于抛异常打断拖放）。</summary>
    private static double GetElementTop(FrameworkElement element)
    {
        try
        {
            return element.TranslatePoint(new Point(0, 0), element).Y;
        }
        catch (InvalidOperationException)
        {
            return 0d;
        }
    }

    private static FrameworkElement? FindElementFor(DependencyObject source)
    {
        for (DependencyObject? current = source; current is not null;)
        {
            if (current is FrameworkElement element)
            {
                return element;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>按行号找回源块（拖放期间块对象可能已被重解析换掉，行号是稳的）。</summary>
    private PrtBlock? FindBlockByLine(int line)
    {
        foreach (var block in FlattenedBlocks())
        {
            if (block.Line == line)
            {
                return block;
            }
        }

        return null;
    }

    /// <summary>自检用：等价于把 <paramref name="source"/> 拖到 <paramref name="target"/> 的指定落点。</summary>
    internal bool MoveBlockToForTest(PrtBlock source, PrtBlock target, BlockDropPlacement placement, out string reason)
        => MoveBlockTo(source, target, placement, out reason);
}
