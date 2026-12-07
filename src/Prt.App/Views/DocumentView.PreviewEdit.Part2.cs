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
}
