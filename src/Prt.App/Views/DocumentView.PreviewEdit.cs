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

    private void AttachTokenChip(RichTextBox editor, InlineUIContainer container)
    {
        if (container.Child is not FrameworkElement element)
        {
            return;
        }

        element.Cursor = Cursors.Hand;
        element.ToolTip = Localizer.T("preview.token.tooltip");

        element.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2)
            {
                e.Handled = true;
                EditTokenChipPayload(editor, container);
                return;
            }

            _tokenDragOrigin = e.GetPosition(editor);
            SelectTokenChip(editor, container);
        };

        element.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _draggingToken is not null)
            {
                return;
            }

            var current = e.GetPosition(editor);
            if (Math.Abs(current.X - _tokenDragOrigin.X) < 4d && Math.Abs(current.Y - _tokenDragOrigin.Y) < 4d)
            {
                return;   // 未超过拖动阈值：仍按"单击选中"处理
            }

            BeginTokenChipDrag(element, container);
        };
    }

    /// <summary>
    /// 取真正包含该行内元素的集合。
    /// <para>
    /// 必须从**拥有它的元素**（段落 / Span）取，而不是用 <c>Inline.SiblingInlines</c>：
    /// 后者返回的是包装集合，<c>InsertAfter</c> / <c>InsertBefore</c> 不认它，
    /// 会抛「不属于此 TextElementCollection」。
    /// </para>
    /// </summary>
    private static InlineCollection? CollectionOf(Inline inline) => inline.Parent switch
    {
        Paragraph paragraph => paragraph.Inlines,
        Span span => span.Inlines,
        _ => null,
    };

    /// <summary>单击：把该 chip 作为整体选中（选中后 Delete 即整体删除，与旧行为一致）。</summary>
    private static void SelectTokenChip(RichTextBox editor, InlineUIContainer container)
    {
        editor.Focus();
        editor.Selection.Select(container.ContentStart, container.ContentEnd);
    }

    /// <summary>双击：弹载荷小面板，改完就地替换 chip（不动源码，提交时才写回）。</summary>
    private void EditTokenChipPayload(RichTextBox editor, InlineUIContainer container)
    {
        if (container.Tag is not EditInline { Token: { } token })
        {
            return;
        }

        if (!EditTokenPayloads.IsEditable(token.Kind))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.tokenlocked", EditTokenPayloads.TitleOf(token.Kind)));
            return;
        }

        if (!EditTokenPayloads.TryDescribe(token.Kind, token.Markup, out var fields, out var reason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.tokenrefused", reason));
            return;
        }

        _tokenPanelOpen = true;
        try
        {
            var dialog = new TokenPayloadDialog(
                Localizer.T("menu.preview.token.editpayload", EditTokenPayloads.TitleOf(token.Kind)),
                fields,
                Window.GetWindow(this));

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            if (!EditTokenPayloads.TryBuild(token.Kind, dialog.Values, token.DisplayText, out var markup, out var display, out reason))
            {
                StatusMessage?.Invoke(this, Localizer.T("status.preview.tokenunchanged", reason));
                return;
            }

            ReplaceTokenChip(editor, container, new EditToken(token.Kind, markup, display));

            if (!string.Equals(markup, token.Markup, StringComparison.Ordinal))
            {
                StatusMessage?.Invoke(this, Localizer.T("status.preview.tokenchanged", token.Markup, markup));
            }
        }
        finally
        {
            _tokenPanelOpen = false;
        }
    }

    /// <summary>
    /// 就地替换 chip：重建它的外观、把 <c>Tag</c> 换成新的中性行内项。
    /// <para>不重排整份流文档——那会丢掉光标与选择；只换这一个内嵌元素。</para>
    /// </summary>
    private void ReplaceTokenChip(RichTextBox editor, InlineUIContainer container, EditToken token)
    {
        if (_editSurfaceStyle is null || _editSession is null)
        {
            return;
        }

        if (CollectionOf(container) is not { } siblings || !siblings.Contains(container))
        {
            return;
        }

        var rebuilt = EditSurfaceBuilder.BuildTokenInline(
            EditInline.NewToken(token),
            _editSurfaceStyle,
            _editSession.Baseline);

        siblings.InsertAfter(container, rebuilt);
        siblings.Remove(container);
        AttachTokenChip(editor, rebuilt);
    }

    /// <summary>按住拖动：走系统拖放通道，落点由 <see cref="OnTokenChipDrop"/> 决定。</summary>
    private void BeginTokenChipDrag(FrameworkElement element, InlineUIContainer container)
    {
        _draggingToken = container;
        try
        {
            DragDrop.DoDragDrop(element, new DataObject(TokenDragFormat, container), DragDropEffects.Move);
        }
        finally
        {
            _draggingToken = null;
        }
    }

    /// <summary>拖放的私有数据格式（只在本进程内用，不做跨应用粘贴）。</summary>
    private const string TokenDragFormat = "PRT.EditSurface.Token";

    private void OnTokenChipDrop(object sender, DragEventArgs e)
    {
        var container = _draggingToken;
        if (container is null || sender is not RichTextBox editor || editor.Document is null)
        {
            return;
        }

        var position = editor.GetPositionFromPoint(e.GetPosition(editor), snapToText: true);
        if (position is null || !TryMoveTokenChip(container, position))
        {
            return;
        }

        e.Handled = true;

        // 落点在同一段内即可重排；跨段（换块）不在本期范围，落点判定已挡在外面。
        StatusMessage?.Invoke(this, Localizer.T("status.preview.tokenmoved"));
    }

    /// <summary>把 chip 移到指定位（同一段内）。返回是否真的移动了。</summary>
    private static bool TryMoveTokenChip(InlineUIContainer container, TextPointer position)
    {
        // 以落点所在的**兄弟行内元素**为锚点插入（不新建容器：复用既有元素，
        // 免去"同一个 UIElement 挂在两个容器下"的父子冲突）。
        // 锚点与自己不在同一容器里即跨段（换块），属块级操作，本期不做。
        if (position.Parent is not Inline anchor
            || ReferenceEquals(anchor, container)
            || !ReferenceEquals(container.Parent, anchor.Parent)
            || CollectionOf(container) is not { } siblings
            || !siblings.Contains(anchor))
        {
            return false;
        }

        siblings.Remove(container);
        if (position.CompareTo(anchor.ContentStart) < 0)
        {
            siblings.InsertBefore(anchor, container);
        }
        else
        {
            siblings.InsertAfter(anchor, container);
        }

        return true;
    }

    /// <summary>自检用：编辑面里当前的令牌（按文档顺序）。</summary>
    internal IReadOnlyList<EditToken> EditSurfaceTokensForTest
    {
        get
        {
            if (_editSession?.Editor.Document is not { } document)
            {
                return Array.Empty<EditToken>();
            }

            var tokens = new List<EditToken>();
            foreach (var container in EnumerateTokenChips(document))
            {
                if (container.Tag is EditInline { Token: { } token })
                {
                    tokens.Add(token);
                }
            }

            return tokens;
        }
    }

    /// <summary>自检用：等价于在小面板里改完点「确定」（只给的字段被覆盖，其余字段原样保留）。</summary>
    internal bool ApplyTokenPayloadForTest(int index, IReadOnlyDictionary<string, string> values, out string reason)
    {
        reason = string.Empty;
        var container = TokenChipAtForTest(index);
        if (container is null || container.Tag is not EditInline { Token: { } token })
        {
            reason = Localizer.T("reason.preview.tokenindex", index);
            return false;
        }

        // 与面板一致：先把当前载荷拆成字段，再用调用方给的值覆盖——只改一个字段时，
        // 其余字段（如引用的显示名）必须原样保留，否则会被静默清空。
        if (!EditTokenPayloads.TryDescribe(token.Kind, token.Markup, out var fields, out reason))
        {
            return false;
        }

        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            merged[field.Name] = field.Value;
        }

        foreach (var pair in values)
        {
            merged[pair.Key] = pair.Value;
        }

        if (!EditTokenPayloads.TryBuild(token.Kind, merged, token.DisplayText, out var markup, out var display, out reason))
        {
            return false;
        }

        ReplaceTokenChip(_editSession!.Editor, container, new EditToken(token.Kind, markup, display));
        return true;
    }

    /// <summary>自检用：等价于把第 <paramref name="from"/> 个令牌拖到第 <paramref name="to"/> 个位置。</summary>
    internal bool MoveTokenForTest(int from, int to)
    {
        var document = _editSession?.Editor.Document;
        if (document is null)
        {
            return false;
        }

        var containers = new List<InlineUIContainer>(EnumerateTokenChips(document));
        if (from < 0 || from >= containers.Count || to < 0 || to >= containers.Count || from == to)
        {
            return false;
        }

        var source = containers[from];
        var anchor = containers[to];
        if (CollectionOf(source) is not { } siblings
            || !ReferenceEquals(source.Parent, anchor.Parent)
            || !siblings.Contains(anchor))
        {
            return false;
        }

        siblings.Remove(source);
        if (from < to)
        {
            siblings.InsertAfter(anchor, source);
        }
        else
        {
            siblings.InsertBefore(anchor, source);
        }

        return true;
    }

    /// <summary>自检用：等价于选中该 chip 后按 Delete。</summary>
    internal bool DeleteTokenForTest(int index)
    {
        var container = TokenChipAtForTest(index);
        if (container is null || CollectionOf(container) is not { } siblings || !siblings.Contains(container))
        {
            return false;
        }

        siblings.Remove(container);
        return true;
    }

    private InlineUIContainer? TokenChipAtForTest(int index)
    {
        var document = _editSession?.Editor.Document;
        if (document is null || index < 0)
        {
            return null;
        }

        var containers = new List<InlineUIContainer>(EnumerateTokenChips(document));
        return index < containers.Count ? containers[index] : null;
    }

    /// <summary>
    /// 提交<strong>容器内的跨行块</strong>（引用 / 告示框里的多行段落）：把编辑内容逐行补回容器前缀后整段替换。
    /// <para>
    /// 这类块在源码里每一行都带前方缀（如 <c>&gt; </c>），若按单块整体替换会把前缀丢掉、写坏容器结构。
    /// 这里把编辑面读出的纯正文按行拆开、逐行重新加上前缀（块首行的前缀取自它自己的源码行），
    /// 再整段写回块首行到块尾行，从而在容器内安全改写跨行正文。
    /// </para>
    /// </summary>
    private void CommitPrefixedMultiline(PrtBlock block, string markup, string note)
    {
        var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.nolinesource"));
            return;
        }

        var line = Editor.Text.Substring(lineStart, lineLength);

        // 前缀优先问**映射层**（解析器逐行记录的容器前缀，P0.2）；没有记录才退回
        // "块自身列号"这一旧口径。反推在引用里恰好等价，但它是隐式假设
        // （"块内每行前缀都等于首行的"）——映射层给的才是事实。
        var mapped = Document?.Prefixes.PrefixOf(block.Line) ?? string.Empty;
        var fallbackPrefix = mapped.Length > 0
            ? mapped
            : line[..Math.Clamp(block.Column - 1, 0, line.Length)];
        if (fallbackPrefix.Length == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.noprefix"));
            return;
        }

        var contentEnd = GetBlockContentEnd(Editor.Text, block);
        if (contentEnd <= lineStart)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.badspan"));
            return;
        }

        // 编辑内容是纯正文行（不含前缀）；逐行补上**该行自己的**容器前缀重建。
        var lines = ToLineFeedOnly(markup).Split('\n');
        var rebuilt = new StringBuilder();
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                rebuilt.Append('\n');
            }

            rebuilt.Append(PrefixForLine(block, i, fallbackPrefix)).Append(lines[i]);
        }

        var replacement = NormalizeNewlines(rebuilt.ToString());

        EndInPlaceEditUi();

        Editor.Select(lineStart, contentEnd - lineStart);
        Editor.SelectedText = replacement;

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, ComposeCommitStatus(Localizer.T("status.preview.committed"), note));
    }

    /// <summary>
    /// 取该块第 <paramref name="offset"/> 行（0 = 块首行）在源码里的容器前缀。
    /// <para>
    /// 已存在的行按映射层的记录取；新增的行（用户多敲了一行）沿用**块首行**的前缀——
    /// 引用块里每一行的前缀相同，这是唯一有依据的推广，且不再依赖"行内下标反推"。
    /// </para>
    /// </summary>
    private string PrefixForLine(PrtBlock block, int offset, string fallbackPrefix)
    {
        var lineNumber = block.Line + offset;
        var prefixes = Document?.Prefixes;
        if (prefixes is not null && prefixes.HasPrefix(lineNumber))
        {
            return prefixes.PrefixOf(lineNumber);
        }

        return fallbackPrefix;
    }

    /// <summary>
    /// 提交**逐字内容块**（代码块 / 公式块）：不做投影、不做转义，直接把围栏之间的正文原样替换。
    /// <para>
    /// 这两类块的内容按标准不解析任何行内标记，若走行内标记的写回路径，
    /// 代码里的 `*`、`[`、`\` 会被加上反斜杠——代码就改坏了。
    /// </para>
    /// </summary>
    private void CommitVerbatimEdit(PrtBlock block, EditSurfaceSession session)
    {
        var range = new TextRange(session.Editor.Document.ContentStart, session.Editor.Document.ContentEnd);
        var content = ToLineFeedOnly(range.Text).TrimEnd('\n');

        if (!TryGetVerbatimBody(block, out var body, out var bodyReason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.writeback.refused", bodyReason));
            return;
        }

        if (!TryValidateVerbatimContent(content, body, out var invalidReason))
        {
            // §4.6（P4）：代码块的正文里出现围栏行时**不再一律拒绝**。
            // 注意：方案原文说的是"加长围栏"，但按《PRT 标准》8.2 / 8.7，围栏以"行首三个同种字符"闭合，
            // 与起始围栏的长度无关——加长并不能避让。可行且合规的等价机制是**换标记**（``` ↔ ~~~）：
            // 只要正文没有占用另一种标记，换过去就能原样装下这些行。
            var switched = false;
            var switchReason = string.Empty;
            if (body.IsBacktickFence)
            {
                switched = TryCommitVerbatimWithSwitchedFence(block, body, content, out switchReason);
            }

            if (!switched)
            {
                StatusMessage?.Invoke(this, Localizer.T("status.preview.writeback.tryesc",
                    switchReason.Length > 0 ? switchReason : invalidReason));
            }

            return;
        }

        var replacement = NormalizeNewlines(content);
        var start = body.Start;
        var end = body.End;

        EndInPlaceEditUi();

        // 空正文时为「插入」：选区长度 0，语义与替换一致（保留撤销栈）。
        Editor.Select(start, end - start);
        Editor.SelectedText = replacement;

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.codecommitted"));
    }

    /// <summary>
    /// 提交**纯文本标题**（章节标题 / 插图题注）：不做转义、不走行内标记路径——
    /// 这类文字在源码里是块头参数值或自由文本，若按行内标记写回，其中的 `*`、`[` 会被加上反斜杠。
    /// </summary>
    private void CommitPlainTitleEdit(PrtBlock block, EditSurfaceSession session)
    {
        var range = new TextRange(session.Editor.Document.ContentStart, session.Editor.Document.ContentEnd);
        var title = ToLineFeedOnly(range.Text).TrimEnd('\n');

        // 章节标题取自 `title=`，缺失时回退到块头自由文本；插图题注只认 `caption=`，缺失即拒绝。
        var isCaption = session.TitleSource == PlainTitleSource.CaptionParameter;
        var parameterName = isCaption ? "caption" : "title";

        if (!TryGetParameterValueRange(
                block,
                parameterName,
                allowFreeTextFallback: !isCaption,
                out var start,
                out var end,
                out var quoted,
                out var reason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.writeback.refused", reason));
            return;
        }

        if (title.Contains('\n', StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.singlelineonly"));
            return;
        }

        if (quoted && title.Contains('"', StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(
                this,
                Localizer.T("status.preview.refused.paramquote", parameterName));
            return;
        }

        EndInPlaceEditUi();

        Editor.Select(start, end - start);
        Editor.SelectedText = title;

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, isCaption ? Localizer.T("status.preview.captioncommitted") : Localizer.T("status.preview.headingcommitted"));
    }

    /// <summary>
    /// 定位块头某个参数值在源码中的文本区间
    /// （<paramref name="quoted"/> 表示该值位于一对引号之内）。
    /// <para>
    /// <paramref name="allowFreeTextFallback"/> 为真时（章节标题），参数不存在则回退到
    /// 块头类型名之后的自由文本；为假时（插图题注）**不猜测来源**，直接拒绝并提示改源码——
    /// 宁可让用户多走一步，也不猜错位置把正文改坏。
    /// </para>
    /// <para>
    /// 定位优先问**解析器产出的块头区间**（<see cref="PrtBlock.BlockHeader"/>，P0.1 起）；
    /// 元数据不可用（没有元数据，或该行带容器前缀、下标口径与本行不同源）时才回退到
    /// <see cref="BlockHeaderReader"/> 的现场扫描。两条路径的结果由自检用例逐条对照。
    /// </para>
    /// </summary>
    private bool TryGetParameterValueRange(
        PrtBlock block,
        string parameterName,
        bool allowFreeTextFallback,
        out int start,
        out int end,
        out bool quoted,
        out string reason)
    {
        start = 0;
        end = 0;
        quoted = false;
        reason = string.Empty;

        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var line = text.Substring(lineStart, lineLength);

        // 1) 解析器产出的块头区间：行号对得上、且下标与**这一行**文本对得上时直接用它，不再扫字符串。
        //    `Matches` 挡的是带容器前缀的块（`> ::: figure …`）——那些块由去掉前缀后的子文本解析，
        //    下标与这里的原始行错开若干字符（逐行前缀区间属 P0.2），此时走回退扫描。
        if (block.BlockHeader is { } header && header.Line == block.Line && header.Matches(line))
        {
            return TryGetParameterValueRangeFromMetadata(
                header,
                lineStart,
                lineLength,
                parameterName,
                allowFreeTextFallback,
                out start,
                out end,
                out quoted,
                out reason);
        }

        // 2) 回退：块头参数（值可带引号，也可不带）。扫描逻辑在 Prt.Core 的 BlockHeaderReader 里，
        //    与解析器共用同一份实现——各扫各的迟早会把值定位到别的参数里。
        if (BlockHeaderReader.TryGetParameterValueRange(line, parameterName, out var valueStart, out var valueLength, out var isQuoted))
        {
            start = lineStart + valueStart;
            end = start + valueLength;
            quoted = isQuoted;
            return end >= start;
        }

        if (line.Contains(parameterName + "=", StringComparison.OrdinalIgnoreCase))
        {
            reason = Localizer.T("reason.preview.paramnolocate", parameterName);
            return false;
        }

        if (!allowFreeTextFallback)
        {
            reason = Localizer.T("reason.preview.parammissing", parameterName);
            return false;
        }

        // 3) 块头类型名之后的自由文本（`::: section 我的标题`）：同样收在 BlockHeaderReader 里。
        if (!line.TrimStart().StartsWith(":::", StringComparison.Ordinal))
        {
            reason = Localizer.T("reason.preview.headingsource");
            return false;
        }

        if (!BlockHeaderReader.TryGetFreeTextRange(line, out var freeTextStart, out _))
        {
            reason = Localizer.T("reason.preview.headinginnerline");
            return false;
        }

        start = lineStart + freeTextStart;
        end = lineStart + lineLength;
        return end > start;
    }

    /// <summary>
    /// 用**块头区间元数据**定位参数值：与回退扫描给出的区间逐字一致（自检有对照用例），
    /// 拒绝时的原因文案也逐字相同——界面不会因为"走了哪条路"而给出不同说法。
    /// </summary>
    private static bool TryGetParameterValueRangeFromMetadata(
        BlockHeaderSpan header,
        int lineStart,
        int lineLength,
        string parameterName,
        bool allowFreeTextFallback,
        out int start,
        out int end,
        out bool quoted,
        out string reason)
    {
        start = 0;
        end = 0;
        quoted = false;
        reason = string.Empty;

        // 参数在：取值区间可用就用它；不可用（引号未闭合、裸值为空）时给出与回退路径同一句原因。
        if (header.Find(parameterName) is { IsFlag: false } parameter)
        {
            if (parameter.HasValue && (parameter.ValueLength > 0 || parameter.Quoted))
            {
                start = lineStart + parameter.ValueStart;
                end = start + parameter.ValueLength;
                quoted = parameter.Quoted;
                return true;
            }

            reason = Localizer.T("reason.preview.paramnolocate", parameterName);
            return false;
        }

        // 参数不在（或只是个没有值的裸标志）：与"没有该参数"同一条路。
        if (!allowFreeTextFallback)
        {
            reason = Localizer.T("reason.preview.parammissing", parameterName);
            return false;
        }

        if (header.FreeText is not { ValueLength: > 0 } freeText)
        {
            // 拿得到元数据即说明这一行确实是 `:::` 起始行，剩下唯一可能就是标题来自块内标题行。
            reason = Localizer.T("reason.preview.headinginnerline");
            return false;
        }

        start = lineStart + freeText.ValueStart;
        end = lineStart + lineLength;
        return end > start;
    }

    /// <summary>取消就地编辑：源码不动，恢复该块的渲染内容。</summary>
    internal void CancelInPlaceEdit()    {
        if (_editBlock is null)
        {
            return;
        }

        EndInPlaceEditUi();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.cancelled"));
    }

    /// <summary>拆除编辑态的界面痕迹（滚动解锁、容器交还渲染），字段全部复位。</summary>
    private void EndInPlaceEditUi()
    {
        Preview.SetScrollLocked(false);

        if (_editSession is not null)
        {
            _editSession.Editor.LostKeyboardFocus -= OnEditSurfaceLostFocus;
            _editSession.Editor.PreviewKeyDown -= OnEditSurfaceKeyDown;
        }

        _editRestore?.Invoke();
        _editRestore = null;
        _editSession = null;
        _editSurfaceStyle = null;
        _editCell = null;
        _editBlock = null;
    }

    /// <summary>编辑面内按键：Ctrl+Enter 提交；Esc 取消；Shift+Enter 拆段；块首 Backspace 并入上一块。</summary>
    private void OnEditSurfaceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelInPlaceEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            CommitInPlaceEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            // Shift+Enter = 拆段（块数会变，动作后状态栏说明可撤销）。
            e.Handled = true;
            SplitBlockAtCaret();
        }
        else if (e.Key == Key.Tab && _editCell is not null && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            // 单元格内 Tab / Shift+Tab = 提交本格并进下一格（WPS / Excel 的连续录入手势）。
            // 编辑面是 RichTextBox，Tab 默认会插入制表符或把焦点移走，必须接管。
            e.Handled = true;
            MoveToAdjacentCell(backwards: Keyboard.Modifiers == ModifierKeys.Shift);
        }
        else if (e.Key == Key.Back
                 && Keyboard.Modifiers == ModifierKeys.None
                 && _editSession is not null
                 && TextBeforeCaret(_editSession.Editor).Length == 0)
        {
            // 块首 Backspace = 并入上一块（不能合并时给出原因，绝不默默改结构）。
            e.Handled = true;
            MergeBlockWithPrevious();
        }
    }

    private void OnEditSurfaceLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // P6（§4.8 第 6 行）：输入法组合中失焦不是"编辑结束"——把焦点要回来，让组合继续。
        // （用户点别处确认候选时也会触发失焦，直接提交会把半截拼音写进文档。）
        if (_imeComposing)
        {
            _editSession?.Editor.Focus();
            return;
        }

        // 打开编辑面自带的右键菜单会把键盘焦点临时移进 ContextMenu：这属于编辑面内部操作，
        // 不是「点击外部提交」。若不拦截，菜单一弹出编辑器就失焦 → 原地提交 → 编辑态被当场拆除。
        if (FocusMovedToContextMenu(e))
        {
            return;
        }

        // 令牌载荷小面板（模态）同样属于编辑面内部操作：它一打开编辑面必然失焦，
        // 若按"点击外部"提交，用户还没改完载荷就已经写回并拆掉了编辑态。
        if (_tokenPanelOpen)
        {
            return;
        }

        CommitInPlaceEdit();
    }

    /// <summary>失焦原因是否为「焦点进入了某个右键菜单」。</summary>
    private static bool FocusMovedToContextMenu(KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not DependencyObject focused)
        {
            return false;
        }

        for (DependencyObject? current = focused; current is not null;)
        {
            if (current is ContextMenu)
            {
                return true;
            }

            var parent = LogicalTreeHelper.GetParent(current);
            if (parent is null && current is Visual or System.Windows.Media.Media3D.Visual3D)
            {
                parent = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }

            current = parent;
        }

        return false;
    }

    /// <summary>
    /// 计算该块在源码中的**可替换区间**。
    /// <para>
    /// 起点一律以**块自身的列号**为基准：顶层块的列号为 1（即行首），而位于容器内的块
    /// （如引用块里的段落）其列号已经跳过了 <c>&gt; </c> 之类的前缀——因此编辑容器内的块
    /// 不会吃掉前缀、不会破坏容器结构。
    /// </para>
    /// <para>
    /// 标题：再跳过 <c>#</c> 与空格（保留层级标记）；列表条目：再跳过列表与任务标记
    /// （保留层级、序号与勾选状态）；段落：替换到该块最后一个内容字符为止（尾随空行留给源码）。
    /// </para>
    /// </summary>
    private bool TryGetReplaceRange(PrtBlock block, out int start, out int end, out string reason)
    {
        start = 0;
        end = 0;
        reason = string.Empty;

        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var line = text.Substring(lineStart, lineLength);
        var offset = Math.Clamp(block.Column - 1, 0, line.Length);

        if (block is HeadingBlock)
        {
            offset = SkipWhile(line, offset, static c => char.IsWhiteSpace(c));
            offset = SkipWhile(line, offset, static c => c == '#');
            offset = SkipWhile(line, offset, static c => char.IsWhiteSpace(c));
            start = lineStart + offset;
            end = lineStart + lineLength;
            return end > start;
        }

        if (block is ListItemBlock)
        {
            offset = SkipListMarker(line, SkipWhile(line, offset, static c => c == ' '));
            start = lineStart + offset;
            end = lineStart + lineLength;
            return end > start;
        }

        var contentStart = lineStart + offset;
        var contentEnd = GetBlockContentEnd(text, block);
        if (contentEnd <= contentStart)
        {
            reason = Localizer.T("reason.preview.badspan");
            return false;
        }

        var trimmed = text.Substring(contentStart, contentEnd - contentStart).TrimEnd();
        if (block.Column > 1 && trimmed.Contains('\n', StringComparison.Ordinal))
        {
            // 容器内的跨行块：每一行都要带前缀（`> ` 等），而写回只能整体替换一次，
            // 无法把前缀逐行补回。此时宁可拒绝，也不能改写出错误的结构。
            reason = Localizer.T("reason.preview.multilineprefix");
            return false;
        }

        start = contentStart;
        end = contentStart + trimmed.Length;
        return end > start;
    }

    /// <summary>
    /// 取本块自有内容的结束字符下标（不含尾随换行）。
    /// <para>
    /// 优先用解析器回填的 <see cref="PrtNode.EndLine"/>——它精确表示「本块消费到哪一行」。
    /// 仅在 EndLine 未知（0）时才退回「下一个块的行首」：那在「本块之后紧跟容器结束围栏」
    /// （如 `::: note` 内只有一个段落）时会多算，把围栏一并替换掉。
    /// </para>
    /// </summary>
    private int GetBlockContentEnd(string text, PrtBlock block)
    {
        if (block.EndLine >= block.Line)
        {
            var (endLineStart, endLineLength) = GetLineSpan(text, block.EndLine);
            if (endLineStart >= 0)
            {
                return endLineStart + endLineLength;
            }
        }

        var (blockEnd, _) = BlockSourceEnd(block);
        return blockEnd;
    }

    /// <summary>从指定下标起按谓词连续跳过若干字符。</summary>
    private static int SkipWhile(string line, int from, Func<char, bool> predicate)
    {
        var index = from;
        while (index < line.Length && predicate(line[index]))
        {
            index++;
        }

        return index;
    }

    // ───────────────────────── 逐字内容块（代码 / 公式）的源区间 ─────────────────────────

    /// <summary>逐字块的正文字符区间与围栏形态。</summary>
    /// <param name="Start">正文起点（首行围栏之后）。</param>
    /// <param name="End">正文终点（结束围栏之前）。</param>
    /// <param name="IsBacktickFence">是否代码围栏（``` / ~~~）；<c>false</c> 表示 <c>:::</c> 围栏。</param>
    /// <param name="Marker">围栏标记字符（代码围栏为 ` 或 ~）。</param>
    /// <param name="OpenerLine">首行围栏的行号。</param>
    /// <param name="CloserLine">结束围栏的行号；<c>-1</c> 表示未闭合（一直到文末）。</param>
    private readonly record struct VerbatimBody(
        int Start,
        int End,
        bool IsBacktickFence,
        char Marker,
        int OpenerLine,
        int CloserLine);

    /// <summary>把任意换行统一为 LF（编辑器读出的文本用 CRLF 表示行内换行）。</summary>
    private static string ToLineFeedOnly(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>
    /// 计算代码块 / 公式块的**正文字符区间**。
    /// <para>
    /// 只替换围栏之间的正文，围栏行本身不动——因此代码块的语言标记、公式块的 `id` / `caption`
    /// 都不会被编辑影响。结束围栏的判定与 <c>ParsingHelpers.ParseFenceLine</c> 严格一致
    /// （缩进不超过 3 的 <c>:::</c>，其内容为空或为 <c>end[…]</c>），否则正文里出现 <c>:::</c>
    /// 就会被误当成结束而算错区间。
    /// </para>
    /// </summary>
    private bool TryGetVerbatimBody(PrtBlock block, out VerbatimBody body, out string reason)
    {
        body = default;
        reason = string.Empty;

        var text = Editor.Text;
        var openerLine = Math.Max(1, block.Line);
        var (openerStart, openerLength) = GetLineSpan(text, openerLine);
        if (openerStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var opener = text.Substring(openerStart, openerLength).TrimStart();
        var isBacktickFence = opener.StartsWith("```", StringComparison.Ordinal)
                              || opener.StartsWith("~~~", StringComparison.Ordinal);

        // 围栏标记优先取**解析器**记下的那个（P4 收尾：围栏区间元数据）；只在它与首行不一致时
        // 才退回现场取字符——那种不一致只可能出现在"源码刚被改、块对象还没重解析"的瞬态。
        var marker = '\0';
        if (isBacktickFence)
        {
            marker = block is CodeBlock { FenceMarker: '`' or '~' } parsed && parsed.FenceMarker == opener[0]
                ? parsed.FenceMarker
                : opener[0];
        }

        var lineCount = CountLines(text);
        var firstLine = openerLine + 1;
        var closerLine = -1;
        for (var line = firstLine; line <= lineCount; line++)
        {
            var (lineStart, lineLength) = GetLineSpan(text, line);
            if (lineStart < 0)
            {
                break;
            }

            if (IsCloserLine(text.Substring(lineStart, lineLength), isBacktickFence, marker))
            {
                closerLine = line;
                break;
            }
        }

        var lastLine = closerLine > 0 ? closerLine - 1 : lineCount;
        var (contentStart, _) = GetLineSpan(text, Math.Min(firstLine, lineCount));
        if (contentStart < 0)
        {
            contentStart = text.Length;
        }

        var contentEnd = contentStart;
        if (lastLine >= firstLine)
        {
            var (lastStart, lastLength) = GetLineSpan(text, lastLine);
            if (lastStart >= 0)
            {
                contentEnd = lastStart + lastLength;
            }
        }

        body = new VerbatimBody(contentStart, contentEnd, isBacktickFence, marker, openerLine, closerLine);
        return true;
    }

    /// <summary>某一行是否会结束当前围栏（与解析器的判定保持一致）。</summary>
    private static bool IsCloserLine(string lineText, bool isBacktickFence, char marker)
    {
        if (isBacktickFence)
        {
            // 与 BlockParser.ParseCodeFence 一致：TrimStart 后前三字符等于围栏字符。
            var trimmedFence = lineText.TrimStart();
            return trimmedFence.Length >= 3
                   && trimmedFence[0] == marker
                   && trimmedFence[1] == marker
                   && trimmedFence[2] == marker;
        }

        // 与 ParsingHelpers.ParseFenceLine 一致：前导空格不超过 3 才视为「行首」。
        var indent = 0;
        while (indent < lineText.Length && lineText[indent] == ' ')
        {
            indent++;
        }

        if (indent > 3)
        {
            return false;
        }

        var trimmed = lineText[indent..];
        if (!trimmed.StartsWith(":::", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = trimmed[3..].Trim();
        return rest.Length == 0
               || string.Equals(rest, "end", StringComparison.Ordinal)
               || rest.StartsWith("end ", StringComparison.Ordinal);
    }

    /// <summary>
    /// 代码正文里出现围栏行时的写回路径（§4.6，P4）：把**整块**重写为另一种围栏标记。
    /// <para>
    /// 为什么是"换标记"而不是"加长"：标准 8.2 / 8.7 把结束行定义为"行首三个同种字符"，
    /// 与起始行长度无关，所以 4 个反引号照样会被正文里的 3 个反引号闭合。三种标记里
    /// ` 与 ~ 都可以起围栏，正文只要没占用另一种就能装下；两种都被正文占用时确实无法表达
    ///（与"正文里成对反引号"同类），此时**拒绝并说明**。
    /// </para>
    /// <para>整块重写（首行围栏 + 正文 + 结束围栏）是一次选区替换：**一步撤销**。</para>
    /// </summary>
    private bool TryCommitVerbatimWithSwitchedFence(
        PrtBlock block,
        VerbatimBody body,
        string content,
        out string reason)
    {
        reason = string.Empty;
        var newMarker = body.Marker == '`' ? '~' : '`';
        var newFence = new string(newMarker, 3);
        var oldFence = new string(body.Marker, 3);

        var hasBacktickLines = false;
        var hasTildeLines = false;
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length >= 3 && trimmed[0] == '`' && trimmed[1] == '`' && trimmed[2] == '`')
            {
                hasBacktickLines = true;
            }

            if (trimmed.Length >= 3 && trimmed[0] == '~' && trimmed[1] == '~' && trimmed[2] == '~')
            {
                hasTildeLines = true;
            }
        }

        if (hasBacktickLines && hasTildeLines)
        {
            reason = Localizer.T("reason.preview.fenceconflict");
            return false;
        }

        if (newMarker == '`' ? hasBacktickLines : hasTildeLines)
        {
            reason = Localizer.T("reason.preview.fencemarkerused");
            return false;
        }

        var text = Editor.Text;
        var (openerStart, openerLength) = GetLineSpan(text, body.OpenerLine);
        if (openerStart < 0)
        {
            reason = Localizer.T("reason.preview.fencenolocate");
            return false;
        }

        var prefix = Document?.Prefixes.PrefixOf(body.OpenerLine) ?? string.Empty;
        var openerText = text.Substring(openerStart, openerLength);
        var openerBody = openerText.TrimStart();
        var suffix = openerBody.StartsWith(oldFence, StringComparison.Ordinal)
            ? openerBody[3..]          // 保留语言标记 / 参数（如 ```csharp 的 "csharp"）
            : string.Empty;

        var rebuilt = new StringBuilder();
        rebuilt.Append(prefix).Append(newFence).Append(suffix).Append('\n');
        foreach (var line in content.Split('\n'))
        {
            rebuilt.Append(prefix).Append(line).Append('\n');
        }

        rebuilt.Append(prefix).Append(newFence);

        // 替换范围：首行围栏行首 → 结束围栏行尾（未闭合时到文末），一次选区替换 = 一步撤销。
        var replaceEnd = text.Length;
        if (body.CloserLine > 0)
        {
            var (closerStart, closerLength) = GetLineSpan(text, body.CloserLine);
            if (closerStart >= 0)
            {
                replaceEnd = closerStart + closerLength;
            }
        }

        EndInPlaceEditUi();

        Editor.Select(openerStart, replaceEnd - openerStart);
        Editor.SelectedText = NormalizeNewlines(rebuilt.ToString());

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.fencechanged", newFence.ToString()));
        return true;
    }

    /// <summary>校验逐字内容不会提前结束所在围栏。</summary>
    private static bool TryValidateVerbatimContent(string content, VerbatimBody body, out string reason)
    {
        reason = string.Empty;
        if (content.Length == 0)
        {
            return true;
        }

        foreach (var line in content.Split('\n'))
        {
            if (!IsCloserLine(line, body.IsBacktickFence, body.Marker))
            {
                continue;
            }

            reason = body.IsBacktickFence
                ? Localizer.T("reason.preview.fenceline", body.Marker.ToString())
                : Localizer.T("reason.preview.closerline");
            return false;
        }

        return true;
    }

    /// <summary>统计文本行数（与 <see cref="GetLineSpan"/> 的行号口径一致）。</summary>
    private static int CountLines(string text)
    {
        var count = 1;
        foreach (var c in text)
        {
            if (c == '\n')
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 跳过列表标记，返回正文起始下标。
    /// <para>
    /// 与 <c>BlockParser.ParseList</c> 的取法一致：先跳无序标记（<c>-</c>/<c>*</c>/<c>+</c>）
    /// 或有序标记（<c>数字.</c>），再跳空白，最后跳任务清单标记（<c>[ ]</c>/<c>[x]</c>）。
    /// </para>
    /// </summary>
    private static int SkipListMarker(string line, int from)
    {
        var index = from;

        if (index < line.Length && (line[index] == '-' || line[index] == '*' || line[index] == '+'))
        {
            index++;
        }
        else
        {
            while (index < line.Length && char.IsAsciiDigit(line[index]))
            {
                index++;
            }

            if (index < line.Length && line[index] == '.')
            {
                index++;
            }
        }

        while (index < line.Length && line[index] == ' ')
        {
            index++;
        }

        if (index + 2 < line.Length && line[index] == '[' && line[index + 2] == ']')
        {
            index += 3;
            while (index < line.Length && line[index] == ' ')
            {
                index++;
            }
        }

        return index;
    }

    /// <summary>把标记文本里的 `\n` 统一为文档实际使用的换行（CRLF 文档不产生混行尾）。</summary>
    private string NormalizeNewlines(string markup)
        => Editor.Text.Contains("\r\n", StringComparison.Ordinal)
            ? markup.Replace("\n", "\r\n", StringComparison.Ordinal)
            : markup;

    /// <summary>
    /// 双击预览中的块 → 可视化编辑（单击仍是「点击定位源码」，两者不冲突）。
    /// <para>
    /// 走<strong>隧道</strong>的 <c>PreviewMouseDown</c>：列表项容器会在冒泡阶段把
    /// <c>MouseLeftButtonDown</c> 标记为已处理，导致 <c>MouseDoubleClick</c> 永不触发。
    /// 隧道阶段自根向下，ListBox 先于列表项收到；这里只在左键第二次按下时进入编辑，
    /// 并吃掉事件阻止列表项做选中处理。
    /// 落在表格单元格上时优先进入<strong>单元格</strong>编辑；否则按块编辑。
    /// </para>
    /// </summary>
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2 || IsEditingInPlace)
        {
            return;
        }

        if (TryBeginEditAt(e.OriginalSource as DependencyObject ?? Preview))
        {
            // 已进入编辑态：吃掉这次点击，别再让列表项去做选中处理。
            e.Handled = true;
        }
    }

    /// <summary>
    /// 按落点进入可视化编辑：先试**单元格**（表格格子的编辑目标是「块 + 行列」），再按块。
    /// <para>与鼠标事件分离，便于单独验证「落点 → 编辑」的分派（自检用）。</para>
    /// </summary>
    internal bool TryBeginEditAt(DependencyObject source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (IsEditingInPlace)
        {
            return false;
        }

        // 空文档占位：命中「可双击首段」占位行则进入空文档首段编辑。
        // 真实鼠标落点是文本内部的 Run（TextElement，非 Visual），不能向下做视觉查找；
        // 沿 parent 向上找挂 HintTag 的框架元素（与块命中定位同源）。
        if (_emptySession is null
            && FindHintAncestor(source) is { } hint)
        {
            return BeginEmptyDocumentEdit(hint);
        }

        if (Preview.TryGetCellAt(source, out var cell) && BeginCellEdit(cell))
        {
            return true;
        }

        return Preview.TryGetBlockAt(source, out var block) && BeginInPlaceEdit(block);
    }

    /// <summary>
    /// 进入新的编辑目标前，处理「上一处还在编辑态」这件事。
    /// <para>
    /// 写回被拒时本工具有意**留在编辑态**（让用户就地修正内容），代价是 <c>IsEditingInPlace</c> 长期为真。
    /// 若此时一律拒绝新落点，用户就再也改不了别的块 / 格——唯一出路是按 Esc，而状态栏那句
    /// 「按 Esc 放弃」读起来更像"这一处就这样了"，于是现象就是「改完一行，别的行怎么点都进不去」。
    /// 这里的口径：
    /// </para>
    /// <list type="bullet">
    ///   <item>落点与当前编辑目标**同一处** → 交给原编辑面继续改（写回被拒本来就要求用户接着改它）；</item>
    ///   <item>落点**不同** → 先把上一处按 Esc 的口径放弃（源码一个字不动——它本来就没写回成功），
    ///         再进入新落点，并如实告诉用户上一处被放弃了。</item>
    /// </list>
    /// <para>
    /// 用 <see cref="EndInPlaceEditUi"/> 而不是 <see cref="CancelInPlaceEdit"/>：后者会触发一次重新解析，
    /// <c>IsParseInProgress</c> 一立起来，紧随其后的进入动作又会被挡回去——那正是要修的那个现象。
    /// 这里源码本来就没被改动过，不必重解析，把编辑面换回渲染内容即可。
    /// </para>
    /// </summary>
    /// <returns>可以继续进入新落点返回 <see langword="true"/>；应让原编辑面继续用返回 <see langword="false"/>。</returns>
    private bool ShouldYieldCurrentEdit(PrtBlock block, TableCellTarget? cell)
    {
        if (!IsEditingInPlace)
        {
            return true;
        }

        var same = cell is not null
            ? _editCell is not null
              && ReferenceEquals(_editCell.TableBlock, cell.TableBlock)
              && _editCell.RowIndex == cell.RowIndex
              && _editCell.CellIndex == cell.CellIndex
            : _editCell is null && ReferenceEquals(_editBlock, block);

        if (same)
        {
            return false;
        }

        EndInPlaceEditUi();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.editmoved"));
        return true;
    }

    /// <summary>当前文档是否为 Markdown 格式。MD 文件的可视化编辑只提供 MD 合法的子集功能。</summary>
    private bool IsMarkdown => Tab.FileFormat == DocumentFileFormat.Markdown;

    /// <summary>
    /// 预览（可视化模式）右键菜单。
    /// <para>
    /// 与源码栏旧菜单同源：撤销 / 重做 / 剪切 / 复制 / 粘贴、选中当前行块、
    /// 「这一行（可视编辑）」（把落点块换成标题 / 列表 / 引用 / 代码 / 普通段落，或整块上下移、
    /// 提高 / 降低层级）与「插入框」（语义框 13 种 / 结构块 8 种 / 基础块 7 种，与源码栏同一份
    /// <see cref="PrtSnippets"/> 目录）。可视化模式无需切回源码栏即可完成这些源码级改写；
    /// 操作写回同一份源码、触发同一次重解析，保留撤销栈。
    /// </para>
    /// <para>
    /// Markdown 文档只提供 MD 合法的子集：语义框与结构块（PRT 专有的 ::: 围栏语法）不出现在
    /// 「插入框」中；缩进 / 反缩进（Tab / Shift+Tab）属于 PRT 层级变更，MD 中不适用，故禁用。
    /// </para>
    /// </summary>
    private void BuildPreviewContextMenu()
    {
        var menu = new ContextMenu();

        // ───── 文本编辑五项：撤销 / 重做 / 剪切 / 复制 / 粘贴 ─────
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.undo"), "Ctrl+Z", () => Undo()));
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.redo"), "Ctrl+Y", () => Redo()));
        menu.Items.Add(new Separator());

        _previewCutItem = CreateCommandItem(Localizer.T("menu.edit.cut"), "Ctrl+X", () => Cut());
        _previewCopyItem = CreateCommandItem(Localizer.T("menu.edit.copy"), "Ctrl+C", () => Copy());
        _previewPasteItem = CreateCommandItem(Localizer.T("menu.edit.paste"), "Ctrl+V", () => Paste());
        menu.Items.Add(_previewCutItem);
        menu.Items.Add(_previewCopyItem);
        menu.Items.Add(_previewPasteItem);

        menu.Items.Add(new Separator());

        // 选中当前“行块”（可视化模式下即落点所在的块；源码栏可见时才是源码整行）。
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.selectline"), "Ctrl+L", () => SelectCurrentUnit()));
        menu.Items.Add(new Separator());

        // ───── 「这一行（可视编辑）」：改块角色 / 移动 / 变层级 ─────
        var lineMenu = new MenuItem { Header = Localizer.T("menu.line.visual") };
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading1"), LineKind.Heading1));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading2"), LineKind.Heading2));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading3"), LineKind.Heading3));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading4"), LineKind.Heading4));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading5"), LineKind.Heading5));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading6"), LineKind.Heading6));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.bullet"), LineKind.Bullet));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.ordered"), LineKind.Ordered));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.task"), LineKind.Task));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.quote"), LineKind.Quote));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.code"), LineKind.Code));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.plain.strip"), LineKind.Plain));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.moveup"), "Alt+↑", () => MoveCurrentUnit(-1)));
        lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.movedown"), "Alt+↓", () => MoveCurrentUnit(+1)));
        // Markdown 不使用 PRT 的缩进 / 反缩进层级变更，MD 文件下禁用。
        if (!IsMarkdown)
        {
            lineMenu.Items.Add(new Separator());
            lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.indent"), "Tab", () => IndentCurrentBlock(deeper: true)));
            lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.outdent"), "Shift+Tab", () => IndentCurrentBlock(deeper: false)));
        }
        menu.Items.Add(lineMenu);

        menu.Items.Add(new Separator());

        // ───── 「插入框」：与源码栏同一份片段目录 ─────
        _insertMenu = new MenuItem { Header = Localizer.T("menu.insertbox") };
        // Markdown 只提供 MD 合法的子集：基础块。语义框与结构块是 PRT 专有的 ::: 围栏语法，
        // 在 MD 文档中不可用，故不出现在「插入框」中。
        if (!IsMarkdown)
        {
            _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupSemantic, Localizer.T("menu.preview.group.semantic")));
            _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupStructure, Localizer.T("menu.preview.group.structure")));
        }
        _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupBasic, Localizer.T("menu.preview.group.basic")));
        menu.Items.Add(_insertMenu);

        _wrapHintItem = new MenuItem
        {
            Header = Localizer.T("menu.insertbox.hint"),
            IsEnabled = false,
        };
        menu.Items.Add(new Separator());
        menu.Items.Add(_wrapHintItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.selectall"), "Ctrl+A", () => SelectAllUnit()));

        menu.Opened += OnPreviewContextMenuOpened;
        _previewContextMenu = menu;
    }

    /// <summary>预览右键菜单打开时按当前选区与落点刷新各项可用性。</summary>
    private void OnPreviewContextMenuOpened(object sender, RoutedEventArgs e)
    {
        var hasSelection = Editor.SelectionLength > 0;

        if (_previewCutItem is not null)
        {
            _previewCutItem.IsEnabled = hasSelection;
        }
        if (_previewCopyItem is not null)
        {
            _previewCopyItem.IsEnabled = hasSelection;
        }
        if (_previewPasteItem is not null)
        {
            // 粘贴恒可用：剪贴板无文本时 Paste() 安静地不做（见 DocumentView.Paste）。
            _previewPasteItem.IsEnabled = true;
        }

        if (_insertMenu is not null)
        {
            _insertMenu.Header = hasSelection
                ? Localizer.T("menu.insertbox.wrap")
                : Localizer.T("menu.insertbox.skeleton");
        }
        if (_wrapHintItem is not null)
        {
            _wrapHintItem.Header = hasSelection
                ? Localizer.T("status.menus.wrapwhat")
                : Localizer.T("status.menus.skeletonwhat");
        }
    }

    /// <summary>「这一行（可视编辑）」下的单项：把落点块改写为指定形态。</summary>
    private MenuItem CreateBlockRoleItem(string label, LineKind kind)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) =>
        {
            if (_lastPreviewBlock is { } block)
            {
                ApplyBlockKind(block, kind);
            }
            else
            {
                StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
            }
        };
        return item;
    }

    /// <summary>提高 / 降低落点块的层级（列表嵌套 / 容器内整体右移）。</summary>
    private void IndentCurrentBlock(bool deeper)
    {
        if (_lastPreviewBlock is { } block)
        {
            // IndentBlock 自行给出"已是最内 / 最外层"或"无法定位块"的提示，这里不再重复发声。
            IndentBlock(block, deeper: deeper);
        }
        else
        {
            StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
        }
    }

    /// <summary>
    /// 在最后点击的块**之后**插入一个空段落（源码级插入）。
    /// <para>
    /// 落点由 <see cref="InsertAfterBlock"/> 按"本块内容末尾"决定：块在容器内时新段落落在容器内，
    /// 不会像过去那样因为取"下一个块的行首"而掉到容器外面。
    /// </para>
    /// </summary>
    private void InsertParagraphAfterCurrentBlock()
    {
        var block = _lastPreviewBlock;
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.clicktarget"));
            return;
        }

        InsertAfterBlock(block, Localizer.T("status.preview.newparagraph"), Localizer.T("status.preview.paragraphinserted"));
    }

    /// <summary>
    /// 删除最后点击的块。
    /// <para>
    /// 走 <see cref="DeleteBlock"/> 的统一区间口径：范围由块自己的 EndLine 决定，
    /// 因此删章节 / 容器时**整棵子树一并删除**（旧实现取"下一个锚点行首"，会把子树留在原地）。
    /// </para>
    /// </summary>
    private void DeleteCurrentBlock()
    {
        var block = _lastPreviewBlock;
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.clicktarget"));
            return;
        }

        DeleteBlock(block, Localizer.T("status.preview.blockdeleted"));
    }
}
