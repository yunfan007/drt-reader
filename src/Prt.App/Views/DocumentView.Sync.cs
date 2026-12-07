using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Prt.App.Models;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 编辑器与预览的联动、滚动同步与高亮（DocumentView 的 partial；D-06）
// M2a：预览换成只读虚拟阅读器，联动从「TextPointer / GetCharacterRect」改为「块 → 列表项」导航；
// 高亮打在已实现容器的整行底色上（未滚到的块没有元素，待它被实例化后由再次联动着色）。
public partial class DocumentView : UserControl
{
    // ─────────────────────────────── 编辑器 ↔ 预览联动 ───────────────────────────────

    /// <summary>
    /// 预览重建后复位联动状态：高亮容器已随列表重建失效需重新落位；但**保留**当前联动的源块，
    /// 以免每次重新解析（打字触发）都把预览重新滚到该块——长块会因此反复跳位、只看到一块的局部。
    /// </summary>
    private void ResetCaretSync()
    {
        _highlightedContainer = null;
        _highlightOriginalBrush = null;
        if (_caretSyncBlock is { } block && !_anchorIndex.ContainsKey(block))
        {
            _caretSyncBlock = null;
        }
    }

    /// <summary>
    /// 编辑器光标 → 虚拟预览：光标所在源块变化时，列表滚动到对应项并给容器着高亮。
    /// </summary>
    private void SyncPreviewToCaret()
    {
        // 就地编辑进行中：联动会改动编辑容器的底色并尝试滚动（已锁定），全部停掉。
        if (IsEditingInPlace || Mode == ViewMode.EditorOnly || _anchorIndex.Count == 0 || Document is null)
        {
            return;
        }

        var (line, _) = CaretPosition;
        var best = FindBlockAtLine(line);
        if (best is null || ReferenceEquals(best, _caretSyncBlock))
        {
            return;
        }

        _caretSyncBlock = best;
        ApplyPreviewHighlight(best);

        if (Mode == ViewMode.Split)
        {
            ScrollVirtualToBlock(best);
        }
    }

    /// <summary>
    /// 源码第 <paramref name="line"/> 行所属的块：可锚定块中「行号不超过该行」的最后一个。
    /// 光标联动与「源码栏不可见时的查找定位」共用同一处判定，避免两套口径。
    /// </summary>
    private PrtBlock? FindBlockAtLine(int line)
    {
        PrtBlock? best = null;
        foreach (var candidate in _anchorIndex.Keys)
        {
            if (candidate.Line <= line && (best is null || candidate.Line > best.Line))
            {
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>
    /// 把预览滚到源码第 <paramref name="line"/> 行所属的块。
    /// <para>源码栏不可见（可视化模式）时，查找 / 替换的结果只能这样呈现——否则「下一个」按下去毫无动静。</para>
    /// </summary>
    private void ScrollPreviewToSourceLine(int line)
    {
        if (FindBlockAtLine(line) is { } block)
        {
            ScrollToBlock(block);
            // 命中处同时高亮：源码栏不可见时，"命中落在哪一块"只能靠这一处视觉反馈。
            ApplyPreviewHighlight(block);
        }
    }

    /// <summary>把预览高亮迁移到指定源块的已实现容器（还原上一个容器的原始背景）。</summary>
    private void ApplyPreviewHighlight(PrtBlock block)
    {
        if (_highlightedContainer is not null)
        {
            _highlightedContainer.SetCurrentValue(BackgroundProperty, _highlightOriginalBrush ?? Brushes.Transparent);
            _highlightedContainer = null;
            _highlightOriginalBrush = null;
        }

        // 目标项尚未被虚拟化实例化时跳过着色：等用户滚动到附近、容器实现后，
        // 下一次光标进入该块（或点击）会再次联动补上。虚拟化下这是预期行为而非缺陷。
        // 项内块（引用里的段落、列表里的条目）没有自己的容器映射，按其所在项取容器。
        //
        // 被「块选区」选中的块**不**上联动高亮：两者共用一个通道（容器底色），
        // 高亮盖上去会把选中的视觉反馈抹掉（P2 块选区，选区优先）。
        if (!IsBlockSelected(block) && TryGetContainerForBlock(block, out var container))
        {
            _highlightOriginalBrush = container.Background;
            container.Background = SyncHighlightBrush;
            _highlightedContainer = container;
        }

        // 容器可能是这一轮才被虚拟化实现的：顺手把选区底色补上（P2 块选区）。
        PaintSelection();
    }

    /// <summary>
    /// 只读虚拟预览中点击任意部分 → 源码栏定位到对应源块所在行：
    /// 点击处所在块整行高亮，源码栏整行选中；同时它也是**块选区**的建立动作
    /// （单击 = 单选、Ctrl = 加/减选、Shift = 从锚点连选、点空白 = 清空）。
    /// <para>
    /// <b>不切换视图模式</b>：可视化模式下点一下预览就变成「分栏」等于替用户改了他的选择；
    /// 该模式下源码栏不可见，就只更新选区（源码级操作仍以落点块为准）。
    /// </para>
    /// </summary>
    private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        // 就地编辑进行中：点在编辑框上不应触发「定位源码」。
        if (e.ChangedButton != MouseButton.Left
            || IsEditingInPlace
            || _anchorIndex.Count == 0
            || e.OriginalSource is System.Windows.Controls.CheckBox)
        {
            return;
        }

        if (!RememberPreviewTarget(e.OriginalSource as DependencyObject ?? Preview, clearOnMiss: true))
        {
            // 点在空白处或空文档占位上：可视化模式下尝试进入空文档编辑；
            // 分栏模式下则作为"取消选中"的自然手势（与 Esc 等价）。
            if (!IsSourcePaneVisible && !IsEditingInPlace)
            {
                if (TryBeginEditOnSingleClick(e.OriginalSource as DependencyObject ?? Preview)
                    || BeginEmptyDocumentEdit(null))
                {
                    return;
                }
            }
            ClearBlockSelection();
            return;
        }

        if (_lastPreviewBlock is not { } block)
        {
            return;
        }

        ApplyPreviewHighlight(block);
        SelectBlockAt(
            block,
            add: (Keyboard.Modifiers & ModifierKeys.Control) != 0,
            range: (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        JumpEditorToBlock(block);

        // 可视化模式（源码栏不可见）下把焦点交给预览：块选区的键盘语义（Delete / Ctrl+C·X·V / Tab）
        // 与既有的 Ctrl+Z/Y 都要靠"焦点在文档视图内"才生效。源码栏可见时 FocusEditor 仍把焦点给源码栏，
        // 于是"点预览后直接打字改源码"这条既有习惯不变。
        FocusEditor();

        // 单击即进入就地编辑（可视化模式）。必须排在 FocusEditor 之后——它会接管焦点，
        // 若排在前面会被 FocusEditor 抢回去，编辑面一失焦就立刻提交了。
        _ = TryBeginEditOnSingleClick(e.OriginalSource as DependencyObject ?? Preview);
    }

    /// <summary>
    /// 可视化模式下**单击**进入就地编辑（原先是双击）。
    /// <para>
    /// 单击这条路本来就有两件事在走，不能互相踩：
    /// </para>
    /// <list type="bullet">
    ///   <item>Ctrl / Shift 点击 = 块选区的加选 / 连选（块级操作的前置动作），不进入编辑；</item>
    ///   <item>按下后拖动超过阈值 = 整块换位置（<see cref="_dragSuppressClick"/> 标记），不进入编辑；</item>
    ///   <item>分栏模式（源码栏可见）下单击仍是"点一下就把源码光标挪到该块"的老习惯，不抢编辑——
    ///         否则「点预览看一眼源码」会变成「进编辑」，源码栏与预览两边同时改，反而更乱。</item>
    /// </list>
    /// <para>与鼠标事件分离，便于单独验证"什么时候进编辑、什么时候不进"（自检用）。</para>
    /// </summary>
    internal bool TryBeginEditOnSingleClick(DependencyObject source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (_dragSuppressClick || IsSourcePaneVisible || IsEditingInPlace)
        {
            return false;
        }

        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0)
        {
            return false;
        }

        return TryBeginEditAt(source);
    }

    /// <summary>
    /// 右键抬起前：在<strong>隧道</strong>阶段先记录落点（供右键菜单与结构操作使用），
    /// 避免 ContextMenuService 打开菜单时 _lastPreviewBlock 仍为空。
    /// </summary>
    private void OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Right)
        {
            return;
        }

        RememberPreviewTarget(e.OriginalSource as DependencyObject ?? Preview);
    }

    /// <summary>
    /// 记录最后一次点击落在哪个块 / 单元格 / 列表条目上。
    /// <para>
    /// 单元格与条目都从**同一个落点**解析：块查询会跳过单元格标记继续向上找块，
    /// 因此两者互不干扰；结构操作各取所需。
    /// </para>
    /// </summary>
    /// <param name="clearOnMiss">
    /// 点在空白处时是否清掉落点块。左键点击传 true（"点空白取消选中"需要这个语义）；
    /// 右键传 false——右键菜单弹出后用户仍可能选菜单项，不该因为落在块与块之间的缝里就丢掉目标。
    /// </param>
    private bool RememberPreviewTarget(DependencyObject source, bool clearOnMiss = false)
    {
        _lastPreviewCell = Preview.TryGetCellAt(source, out var cell) ? cell : null;
        _lastPreviewItem = null;
        _lastPreviewStructureContainer = Preview.TryGetStructureContainerAt(source, out var container)
            ? container
            : null;

        if (!Preview.TryGetBlockAt(source, out var block))
        {
            if (clearOnMiss)
            {
                // 点在块与块之间的缝里：没有落点块。左键点击据此"取消选中"。
                _lastPreviewBlock = null;
            }

            return false;
        }

        _lastPreviewBlock = block;
        _lastPreviewItem = block as ListItemBlock;
        return true;
    }

    /// <summary>
    /// 把源码栏的选区挪到指定源块所在行。
    /// <para>
    /// <b>不改变视图模式</b>：可视化模式（仅预览）下点一下预览就切成「分栏」，等于把用户自己
    /// 选定的视图模式丢掉——而单击抬起正是双击进入编辑的第一下，于是「一编辑就变分栏」。
    /// 这里只挪选区：插入片段 / 块属性 / 结构操作等源码级操作仍以落点块为准。
    /// 源码栏不可见时不给它焦点、也不滚它（宽度为 0，抢焦点只会让后续键入写进看不见的文本框）。
    /// </para>
    /// </summary>
    private void JumpEditorToBlock(PrtBlock block)
    {
        var line = Math.Max(1, block.Line);
        var (start, length) = GetLineSpan(Editor.Text, line);
        if (start < 0)
        {
            return;
        }

        if (!IsSourcePaneVisible)
        {
            Editor.Select(start, length);
            return;
        }

        Editor.Focus();
        Editor.Select(start, length);
        ScrollEditorGuarded(line);
    }

    /// <summary>自检用：等价于在预览里单击该块（走与鼠标抬起相同的「定位源码」路径）。</summary>
    internal void JumpEditorToBlockForTest(PrtBlock block) => JumpEditorToBlock(block);

    /// <summary>某块源码行范围的结束字符下标（用于在块内定位文字）。</summary>
    private (int End, int StartLine) BlockSourceEnd(PrtBlock block)
    {
        var ordered = _anchorIndex.Keys.Where(b => b.Line > 0).OrderBy(b => b.Line).ToList();
        var endLine = int.MaxValue;
        foreach (var candidate in ordered)
        {
            if (candidate.Line > block.Line && candidate.Line < endLine)
            {
                endLine = candidate.Line;
            }
        }

        return endLine == int.MaxValue
            ? (Editor.Text.Length, block.Line)
            : (GetLineSpan(Editor.Text, endLine).Start, block.Line);
    }

    private void ScrollEditorGuarded(int line)
    {
        _programmaticScroll = true;
        try
        {
            Editor.ScrollToLine(Math.Max(1, line));
        }
        finally
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _programmaticScroll = false));
        }
    }

    /// <summary>视觉化编辑高亮画刷（半透明主题蓝，浅深色主题下均可辨识）。</summary>
    private static readonly Brush SyncHighlightBrush = CreateSyncHighlightBrush();

    private static Brush CreateSyncHighlightBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(64, 0x09, 0x69, 0xDA));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// 把键盘焦点交给源码栏。源码栏不可见（可视化模式）时改为把焦点留在预览：
    /// 源码栏宽度为 0，焦点一旦落进去，之后的键入会静默写进看不见的文本框
    /// （用户只看到预览在变，却没有任何光标与回显位置）。
    /// </summary>
    public void FocusEditor()
    {
        if (!IsSourcePaneVisible && _previewScroll is not null)
        {
            _previewScroll.Focus();
            return;
        }

        Editor.Focus();
    }

    // ─────────────────────────────── 滚动同步 ───────────────────────────────

    private void AttachScrollSync()
    {
        _editorScroll = FindDescendant<ScrollViewer>(Editor);
        _previewScroll = FindDescendant<ScrollViewer>(Preview);

        if (_editorScroll is not null)
        {
            _editorScroll.ScrollChanged += OnEditorScrollChanged;
        }
        if (_previewScroll is not null)
        {
            _previewScroll.ScrollChanged += OnPreviewScrollChanged;
        }
    }

    private void OnEditorScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_syncingScroll || _programmaticScroll || Mode != ViewMode.Split || _previewScroll is null)
        {
            return;
        }
        if (Math.Abs(e.VerticalChange) < 0.01 && Math.Abs(e.ExtentHeightChange) < 0.01)
        {
            return;
        }

        _syncingScroll = true;
        try
        {
            SyncScrollRatio(_editorScroll, _previewScroll);
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private void OnPreviewScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_syncingScroll || _programmaticScroll || Mode != ViewMode.Split || _editorScroll is null)
        {
            return;
        }
        if (Math.Abs(e.VerticalChange) < 0.01)
        {
            return;
        }

        _syncingScroll = true;
        try
        {
            SyncScrollRatio(_previewScroll, _editorScroll);
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private static void SyncScrollRatio(ScrollViewer? source, ScrollViewer? target)
    {
        if (source is null || target is null || source.ScrollableHeight <= 0 || target.ScrollableHeight <= 0)
        {
            return;
        }

        var ratio = source.VerticalOffset / source.ScrollableHeight;
        target.ScrollToVerticalOffset(ratio * target.ScrollableHeight);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed)
            {
                return typed;
            }
            var nested = FindDescendant<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }
        return null;
    }
}
