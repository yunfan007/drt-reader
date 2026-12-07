using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Rendering.EditSurface;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 预览的块级操作与就地编辑（DocumentView 的 partial；D-06）。
//
// 编辑模型（2026-09-29 定案，替代原「编辑源码文本框」的做法）：
//   双击预览中的块 → 该块原地变为**富文本编辑面**，其字体、字号、颜色、行高与最终渲染完全一致
//   （所见即所得）；编辑期锁定预览滚动，被编辑的容器因此不会被虚拟化回收。
//
//   提交时把编辑面回读为中性模型，经 InlineMarkupWriter 写回 PRT 行内标记，
//   以「选区替换」落入源码栏（保留 TextBox 撤销栈 → 一次提交 = 一步撤销），随后立即重新解析渲染。
//   写回前会做**回读自检**：若内容无法用行内语法安全表达（如行首 `//`、`- `），
//   则拒绝写回并保留编辑态，绝不把用户内容悄悄改写成别的结构。
public partial class DocumentView : UserControl
{
    /// <summary>编辑中的源块（null = 不在编辑态）。单元格编辑时是被编辑格所属的表格块。</summary>
    private PrtBlock? _editBlock;

    /// <summary>编辑中的表格单元格（null = 当前不是单元格编辑）。</summary>
    private TableCellTarget? _editCell;

    /// <summary>当前编辑面的会话（编辑控件 + 基线排版）。</summary>
    private EditSurfaceSession? _editSession;

    /// <summary>编辑面所用的预览样式（回读格式时与构建时保持一致）。</summary>
    private PreviewStyle? _editSurfaceStyle;

    /// <summary>还原挂载现场：整项替换时为「清空容器内容」，项内替换时为「把原元素换回面板」。</summary>
    private Action? _editRestore;

    /// <summary>当前是否处于就地编辑态（供联动 / 渲染 / 自检判断）。</summary>
    internal bool IsInPlaceEditing => _editBlock is not null;

    /// <summary>当前就地编辑面的编辑控件（自检驱动用）。</summary>
    internal RichTextBox? InPlaceEditor => _editSession?.Editor;

    /// <summary>编辑面当前文本（自检驱动用；正常交互直接在编辑面里打字）。</summary>
    internal string InPlaceEditText
    {
        get
        {
            if (_editSession is null)
            {
                return string.Empty;
            }

            var range = new TextRange(_editSession.Editor.Document.ContentStart, _editSession.Editor.Document.ContentEnd);
            return range.Text.TrimEnd('\r', '\n');
        }
        set
        {
            if (_editSession is null)
            {
                return;
            }

            // 自检注入：整篇替换为纯文本（换行按块内换行处理，与回车语义一致）。
            var editor = _editSession.Editor;
            editor.Document.Blocks.Clear();
            var paragraph = new Paragraph();
            var parts = value.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    paragraph.Inlines.Add(new LineBreak());
                }

                if (parts[i].Length > 0)
                {
                    paragraph.Inlines.Add(new Run(parts[i]) { FontSize = _editSession.Baseline.FontSize });
                }
            }

            editor.Document.Blocks.Add(paragraph);
        }
    }

    /// <summary>预览滚动是否已锁定（就地编辑期间应为 true）。</summary>
    internal bool IsPreviewScrollLocked => Preview.IsScrollLocked;

    /// <summary>当前编辑面的基线字号（自检核对所见即所得用）。</summary>
    internal double InPlaceEditBaselineFontSize => _editSession?.Baseline.FontSize ?? 0d;

    /// <summary>当前编辑面的编辑控件（自检核对行内格式联动用）。</summary>
    internal RichTextBox? InPlaceEditEditor => _editSession?.Editor;

    /// <summary>自检用：当前正在编辑的是否就是该块（核对「最内层块」命中）。</summary>
    internal bool IsEditingBlock(PrtBlock block) => ReferenceEquals(_editBlock, block);

    /// <summary>自检用：按表格块与行列直接进入单元格编辑（等价于双击该格）。</summary>
    internal bool BeginCellEditAt(PrtBlock tableBlock, int rowIndex, int cellIndex)
        => BeginCellEdit(new TableCellTarget(tableBlock, rowIndex, cellIndex));

    /// <summary>自检用：当前正在编辑的单元格坐标（不在单元格编辑态返回 null）。</summary>
    internal (int Row, int Cell)? EditingCellForTest
        => _editCell is { } cell ? (cell.RowIndex, cell.CellIndex) : null;

    /// <summary>自检用：走与 Tab 键完全相同的一条换格路径。</summary>
    internal void MoveToAdjacentCellForTest(bool backwards) => MoveToAdjacentCell(backwards);

    /// <summary>
    /// 进入一个源块的可视化编辑态：锁定预览滚动，把该块的**渲染结果**放进原地富文本编辑面。
    /// <para>
    /// 容器尚未被虚拟化实例化时先滚动过去再试；仍取不到（无布局 / 无效块）则返回 false。
    /// 解析在途时同样拒绝——渲染马上会重建列表，编辑态撑不过去。
    /// </para>
    /// </summary>
    internal bool BeginInPlaceEdit(PrtBlock block)
    {
        if (Document is null || IsParseInProgress || block.Line <= 0)
        {
            return false;
        }

        // 同 BeginCellEdit：落点不同就先与上一处了断，不能把用户锁死在编辑态里。
        if (!ShouldYieldCurrentEdit(block, null))
        {
            return false;
        }

        if (!EditSurfaceFactory.CanEdit(block))
        {
            StatusMessage?.Invoke(
                this,
                Localizer.T("status.preview.noeditable"));
            return false;
        }

        if (!TryResolveEditHost(block, out var container, out var targetElement))
        {
            return false;
        }

        var style = _previewStyle;
        if (style is null)
        {
            return false;
        }

        var viewportHeight = _previewScroll?.ViewportHeight ?? 600;
        var session = EditSurfaceFactory.Create(block, style, viewportHeight);
        if (session is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.nolocate"));
            return false;
        }

        // 挂载：块本身就是整项时替换容器内容；块在项内（引用里的段落、列表里的条目、
        // 布局块里的段落）时只替换它对应的那一个渲染元素，父级结构原样保留。
        // 若项内元素找不到，**不得**退化成整项替换——那会让用户点一段却把整个容器换掉。
        Action restore;
        // 「块本身就是整项」只有当该块的渲染根元素就是列表项的根内容时才成立。
        // 不能简单用「块所在容器 == 项容器」判定：顶层区块 / 插图的容器就是项容器（恒等式），
        // 但它们的可编辑挂载点是项内的**子元素**（章节标题、图题注）——若按整项替换，
        // 会把整个章节的正文 / 整张插图的图片一起换成标题编辑框，正文与图片在编辑态全部消失。
        var blockIsTheItem = targetElement is not null
                             && ReferenceEquals(container.Content, targetElement);
        if (blockIsTheItem)
        {
            var hostContainer = container;
            hostContainer.Content = session.Root;
            restore = () => hostContainer.Content = null;
        }
        else if (targetElement is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.noelement"));
            return false;
        }
        else if (!EditSurfaceHost.TryReplace(targetElement, session.Root, out restore))
        {
            return false;
        }

        AttachEditSurfaceHandlers(session.Editor);

        _editBlock = block;
        _editSession = session;
        _editSurfaceStyle = style;
        _editRestore = restore;

        Preview.SetScrollLocked(true);
        AttachTokenChips(session.Editor);
        session.Editor.Focus();
        session.Editor.CaretPosition = session.Editor.Document.ContentEnd;
        StatusMessage?.Invoke(this, Localizer.T("status.preview.entered"));
        return true;
    }

    /// <summary>
    /// 定位该块的挂载点：所在列表项容器 + 该块在容器内对应的渲染元素。
    /// <para>
    /// 块可能是**项内块**（引用块里的段落、列表里的条目），因此不能假设它就是整项；
    /// 项内块要按「块 → 项索引 → 项容器」的路径反查，再在容器内找到它自己的那个元素。
    /// </para>
    /// </summary>
    private bool TryResolveEditHost(
        PrtBlock block,
        out System.Windows.Controls.ContentControl container,
        out FrameworkElement? targetElement)
    {
        container = null!;
        targetElement = null;

        if (!_anchorIndex.TryGetValue(block, out var index))
        {
            return false;
        }

        var item = Preview.Items.GetItemAt(index);
        if (item is null)
        {
            return false;
        }

        if (!Preview.TryGetRealizedContainerForItem(item, out var host))
        {
            Preview.ScrollToIndex(index);
            Preview.UpdateLayout();
            if (!Preview.TryGetRealizedContainerForItem(item, out host))
            {
                return false;
            }
        }

        container = host;
        targetElement = FindTaggedElement(host, block);
        return true;
    }

    /// <summary>取该块当前已实现的容器（项级块直取；项内块则取它所在的那一项）。</summary>
    private bool TryGetContainerForBlock(PrtBlock block, out System.Windows.Controls.ContentControl container)
    {
        if (Preview.TryGetRealizedContainer(block, out container))
        {
            return true;
        }

        container = null!;
        if (!_anchorIndex.TryGetValue(block, out var index))
        {
            return false;
        }

        var item = Preview.Items.GetItemAt(index);
        return item is not null && Preview.TryGetRealizedContainerForItem(item, out container);
    }

    /// <summary>在容器内查找带指定源块标记的**最内层**渲染元素。</summary>
    private static FrameworkElement? FindTaggedElement(DependencyObject root, PrtBlock block)
        => FindTaggedElement(root, tag => tag is PrtBlock tagged && ReferenceEquals(tagged, block));

    /// <summary>
    /// 在容器内查找标记满足条件的**最内层**渲染元素。
    /// <para>
    /// 必须是「最内层」：章节块的容器与它的标题元素、表格容器与它的单元格都会共用标记体系，
    /// 若返回外层容器，编辑就会把整个章节 / 整张表换掉。
    /// </para>
    /// <para>internal：自检要按「落点元素」驱动编辑分派，复用同一处走查，避免两套实现。</para>
    /// </summary>
    internal static FrameworkElement? FindTaggedElement(DependencyObject root, Func<object?, bool> matches)
    {
        // 落点可能是文本内部的 Run（TextElement，不是 Visual）：对非 Visual 调用
        // VisualTreeHelper.GetChildrenCount 会抛「不是 Visual 或 Visual3D」。文本元素
        // 不挂块标记，无需下钻，直接排除即可（其宿主 TextBlock 是 Visual，属 Visual 树）。
        if (root is not Visual)
        {
            return null;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindTaggedElement(VisualTreeHelper.GetChild(root, i), matches);
            if (found is not null)
            {
                return found;
            }
        }

        return root is FrameworkElement element && matches(element.Tag) ? element : null;
    }

    /// <summary>
    /// 沿 parent 向上找挂空文档占位标记的元素（真实鼠标落点是文本内部的 Run，非 Visual，
    /// 不能向下做视觉查找；与块命中定位同源：Run → 宿主元素）。
    /// </summary>
    private static FrameworkElement? FindHintAncestor(DependencyObject source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is FrameworkElement { Tag: { } tag }
                && ReferenceEquals(tag, Prt.App.Rendering.EmptyDocumentHint.HintTag))
            {
                return (FrameworkElement)current;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }


    internal void CommitInPlaceEdit()
    {
        if (_editBlock is null || _editSession is null || _editSurfaceStyle is null)
        {
            return;
        }

        // P6：IME 组合中 / 拖放中不提交（所有提交路径都从这里过：Ctrl+Enter 与失焦都走它）。
        if (!CanCommitEditSurface())
        {
            return;
        }

        var block = _editBlock;
        var session = _editSession;

        if (_editCell is not null)
        {
            CommitCellEdit();
            return;
        }

        if (session.Kind == EditSurfaceKind.Verbatim)
        {
            CommitVerbatimEdit(block, session);
            return;
        }

        if (session.Kind == EditSurfaceKind.PlainTitle)
        {
            CommitPlainTitleEdit(block, session);
            return;
        }

        var runs = EditSurfaceReader.Read(session.Editor.Document, _editSurfaceStyle, session.Baseline);

        // 落点决定行首守卫的作用范围（P1）：
        //  · 列表项正文：第 1 行前面还有列表标记（只走行内解析），续行才走块级解析；
        //  · 标题正文：落在 `# ` 之后（只走行内解析），而且**只能单行**——多行会把标题拆成两行、
        //    第二行变成段落（旧行为是静默拆开）；
        //  · 其余块：每一行都会被块级解析。
        var target = block switch
        {
            ListItemBlock => MarkupTarget.ListItemBody,
            HeadingBlock => MarkupTarget.InlineOnly,
            _ => MarkupTarget.BlockLines,
        };

        var write = InlineMarkupWriter.TryWrite(runs, target);
        if (!write.Success)
        {
            ReportWriteRefused(write.FailureReason);
            return;
        }

        // 列表条目：**条目正文**只能单行。多行正文会被解析器当成"该条目的续行"→ 变成**子块**，
        // 下次打开编辑面就只剩正文那一行（用户会以为第二行丢了）。
        // P3 起子块有了正经入口，所以这里把去处说清楚，而不是只丢一句"还不能"：
        //   · 想给条目加内容块 → 右键「插入块 → 插入到该块内部」（缩进按条目结构生成）；
        //   · 想整段改结构 → 「编辑此块源码」。
        if (block is ListItemBlock item
            && (write.Markup.Contains('\n', StringComparison.Ordinal) || item.Children.Count > 0))
        {
            ReportWriteRefused(
                item.Children.Count > 0
                    ? Localizer.T("reason.preview.listitem.subblocks")
                    : Localizer.T("reason.preview.listitem.singleline"));
            return;
        }

        // 容器内的跨行块（引用 / 嵌套引用里的多行段落、**列表条目里的子块**）：逐行补回前缀，而不是拒绝写回。
        // 门槛问的是"这一行在源码里有没有前缀"——优先问**映射层**（解析器逐行记录，P0.2/P3），
        // 没有记录才退回"块自身列号"。只看列号会把列表条目的子段落漏掉：子段落由子解析器产出，
        // 列号是 1，但它明明缩进在条目里（P3 列表一期修的就是这一处）。
        // 判定看的是「**目标区间**跨多行」或「新内容跨行」——只看新内容会把
        // 「把两行合成一行」这种本来安全的操作也拒掉。
        var mappedPrefix = Document?.Prefixes.PrefixOf(block.Line) ?? string.Empty;
        if ((mappedPrefix.Length > 0 || block.Column > 1)
            && (write.Markup.Contains('\n', StringComparison.Ordinal) || block.EndLine > block.Line))
        {
            CommitPrefixedMultiline(block, write.Markup, write.Note);
            return;
        }

        if (!TryGetReplaceRange(block, out var start, out var end, out var rangeReason))
        {
            ReportWriteRefused(rangeReason);
            return;
        }

        var markup = NormalizeNewlines(write.Markup);

        EndInPlaceEditUi();

        if (end > start)
        {
            Editor.Select(start, end - start);
            Editor.SelectedText = markup;   // 选区替换：保留撤销栈
        }

        // 立即解析刷新（不等防抖）：就地编辑是离散动作，提交就该立刻看到结果。
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, ComposeCommitStatus(Localizer.T("status.preview.committed"), write.Note));
    }

    /// <summary>提交提示：有降级说明时接在后面（不让"样式被改过"这件事悄悄发生）。</summary>
    private static string ComposeCommitStatus(string status, string note)
        => note.Length == 0 ? status : status + "；" + note;

    /// <summary>
    /// 写回被拒时的统一提示：**说明原因 + 给出一键出口**（对等方案 §1.1③：不允许"点了没反应"或"只说不行"）。
    /// <para>
    /// 出口就是预览右键菜单里常驻的「编辑此块源码」——把该块源码原样放进原地等宽框，
    /// 与源码栏是同一种编辑，且不必切换视图模式。
    /// </para>
    /// </summary>
    private void ReportWriteRefused(string reason)
    {
        StatusMessage?.Invoke(
            this,
            Localizer.T("status.preview.refused.esc", reason));
    }

    // ───────────────────────── 令牌 chip 的交互（P1 令牌 chip 化） ─────────────────────────

    /// <summary>载荷面板是否打开着（打开期间的失焦不算"点外部提交"）。</summary>
    private bool _tokenPanelOpen;

    /// <summary>正在被拖动的令牌 chip（null 表示没有拖动）。</summary>
    private InlineUIContainer? _draggingToken;

    /// <summary>按下左键时的位置（用于拖动阈值判定，避免把单击当拖动）。</summary>
    private Point _tokenDragOrigin;

    /// <summary>
    /// 给编辑面里的**令牌 chip** 挂上交互：单击选中、双击改载荷、按住拖动换位置、可整体删除。
    /// <para>
    /// 为什么在视图层挂、而不是在构建器里挂：构建器只负责"画"（<c>Prt.App.Rendering</c> 不碰会话状态），
    /// 而这三个动作都要用到当前编辑会话、状态栏与撤销栈——它们都在 <see cref="DocumentView"/> 手上。
    /// </para>
    /// </summary>
    private void AttachTokenChips(RichTextBox editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        if (editor.Document is null)
        {
            return;
        }

        editor.AllowDrop = true;
        editor.Drop -= OnTokenChipDrop;
        editor.Drop += OnTokenChipDrop;

        foreach (var container in EnumerateTokenChips(editor.Document))
        {
            AttachTokenChip(editor, container);
        }
    }

    private static IEnumerable<InlineUIContainer> EnumerateTokenChips(FlowDocument document)
    {
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph)
            {
                continue;
            }

            foreach (var container in EnumerateTokenChips(paragraph.Inlines))
            {
                yield return container;
            }
        }
    }

    private static IEnumerable<InlineUIContainer> EnumerateTokenChips(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case InlineUIContainer { Tag: EditInline { Kind: EditInlineKind.Token } } container:
                    yield return container;
                    break;

                // Span 必须在 Hyperlink 之后：Hyperlink 派生自 Span。
                case Hyperlink hyperlink:
                    foreach (var nested in EnumerateTokenChips(hyperlink.Inlines))
                    {
                        yield return nested;
                    }
                    break;

                case Span span:
                    foreach (var nested in EnumerateTokenChips(span.Inlines))
                    {
                        yield return nested;
                    }
                    break;
            }
        }
    }

}
