using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Rendering;
using Prt.App.Rendering.EditSurface;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 空文档首段编辑（DocumentView 的 partial）。
//
// 空文档（没有任何正文块）时预览注入一个「可双击首段」占位（见
// VirtualPreviewBuilder.EmptyDocumentHint）。双击占位进入一个空段落富文本编辑面，
// 内容投影后写回为文档源码首段；空内容则取消。全程不套任何分栏 / 布局容器——
// 写回的就是一个普通段落，分栏只能由用户显式支配。
public partial class DocumentView
{
    private EditSurfaceSession? _emptySession;
    private Action? _emptyRestore;

    /// <summary>当前是否处于空文档首段编辑态（联动 / 渲染 / 自检判断）。</summary>
    internal bool IsEmptyDocEditing => _emptySession is not null;

    /// <summary>空文档编辑面的编辑控件（自检驱动用）。</summary>
    internal RichTextBox? EmptyDocEditor => _emptySession?.Editor;

    /// <summary>空文档编辑面当前文本（自检驱动用；正常交互直接在编辑面里打字）。</summary>
    internal string EmptyDocEditText
    {
        get
        {
            if (_emptySession is null)
            {
                return string.Empty;
            }

            var range = new TextRange(_emptySession.Editor.Document.ContentStart, _emptySession.Editor.Document.ContentEnd);
            return range.Text.TrimEnd('\r', '\n');
        }
        set
        {
            if (_emptySession is null)
            {
                return;
            }

            var editor = _emptySession.Editor;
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
                    paragraph.Inlines.Add(new Run(parts[i]) { FontSize = _emptySession.Baseline.FontSize });
                }
            }

            editor.Document.Blocks.Add(paragraph);
        }
    }

    /// <summary>
    /// 进入空文档的首段编辑：用空段落编辑面替换占位元素，用户直接在预览里输入。
    /// <para>与 <see cref="BeginInPlaceEdit"/> 不同：没有真实源块 / 源码行，因此不走
    /// 锚点定位，只在占位元素处就地挂载一个空白富文本框。</para>
    /// </summary>
    private bool BeginEmptyDocumentEdit(FrameworkElement? hintElement)
    {
        if (_emptySession is not null || _editBlock is not null || IsParseInProgress)
        {
            return false;
        }

        if (_previewStyle is not { } style)
        {
            return false;
        }

        var viewportHeight = _previewScroll?.ViewportHeight ?? 600;
        var session = EditSurfaceFactory.Create(new ParagraphBlock(), style, viewportHeight);
        if (session is null)
        {
            return false;
        }

        // 挂载点：空文档占位是**整项内容**，占位 TextBlock 的视觉父是列表项模板内的
        // ContentPresenter（不是 Panel/Border/ContentControl/Decorator），EditSurfaceHost.TryReplace
        // 不支持它。正确做法是沿 parent 找到承载这一项的 ContentControl（ListBoxItem），
        // 替换它的 Content——空占位本来就是那一项，整项替换不丢任何上下文。
        Action restore;

        if (hintElement is not null)
        {
            var host = FindHintItemContentControl(hintElement);
            if (host is null)
            {
                return false;
            }

            host.Content = session.Root;
            restore = () => host.Content = hintElement;
        }
        else
        {
            var originalItemsSource = Preview.ItemsSource;
            Preview.ItemsSource = null;
            Preview.Items.Clear();
            Preview.Items.Add(session.Root);
            restore = () =>
            {
                Preview.Items.Clear();
                Preview.ItemsSource = originalItemsSource;
            };
        }

        session.Editor.LostKeyboardFocus += OnEmptyDocLostFocus;
        session.Editor.PreviewKeyDown += OnEmptyDocKeyDown;

        _emptySession = session;
        _emptyRestore = restore;
        _editSurfaceStyle = style;

        Preview.SetScrollLocked(true);
        session.Editor.Focus();
        session.Editor.CaretPosition = session.Editor.Document.ContentEnd;
        StatusMessage?.Invoke(this, "已进入空文档编辑（预览滚动已锁定）：Ctrl+Enter 或点击外部提交，Esc 取消");
        return true;
    }

    /// <summary>沿 parent 向上找承载占位项的 ContentControl（空占位是整项内容，其宿主即列表项容器）。</summary>
    private static ContentControl? FindHintItemContentControl(FrameworkElement hint)
    {
        DependencyObject? current = hint;
        while (current is not null)
        {
            if (current is ContentControl { } control && current is System.Windows.Controls.ListBoxItem)
            {
                return control;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>提交空文档首段编辑：内容投影成 PRT 标记写回为源码首段。</summary>
    internal void CommitEmptyDocumentEdit()
    {
        if (_emptySession is not { } session || _editSurfaceStyle is not { } style)
        {
            return;
        }

        var runs = EditSurfaceReader.Read(session.Editor.Document, style, session.Baseline);
        var write = InlineMarkupWriter.TryWrite(runs);
        EndEmptyEditUi();

        if (!write.Success)
        {
            StatusMessage?.Invoke(this, "未写回：" + write.FailureReason + "。请调整内容或按 Esc 放弃。");
            Reparse();
            return;
        }

        var markup = NormalizeNewlines(write.Markup);
        if (string.IsNullOrWhiteSpace(markup))
        {
            StatusMessage?.Invoke(this, "未写入：内容为空，已保持在编辑态");
            Reparse();
            return;
        }

        // 空文档当前没有可编辑块；直接以首段结果作为整篇源码（若有残留空源码则一并被替换）。
        Editor.Text = markup;
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, "已在预览里创建第一段");
    }

    /// <summary>取消空文档首段编辑：恢复占位，不写任何内容。</summary>
    internal void CancelEmptyDocumentEdit()
    {
        if (_emptySession is null)
        {
            return;
        }

        EndEmptyEditUi();
        Reparse();
        StatusMessage?.Invoke(this, "已取消空文档编辑");
    }

    private void EndEmptyEditUi()
    {
        Preview.SetScrollLocked(false);

        if (_emptySession is not null)
        {
            _emptySession.Editor.LostKeyboardFocus -= OnEmptyDocLostFocus;
            _emptySession.Editor.PreviewKeyDown -= OnEmptyDocKeyDown;
        }

        _emptyRestore?.Invoke();
        _emptyRestore = null;
        _emptySession = null;
    }

    private void OnEmptyDocKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEmptyDocumentEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            CommitEmptyDocumentEdit();
        }
    }

    private void OnEmptyDocLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // 与就地编辑一致：右键菜单抢焦点不算「点击外部提交」（否则菜单一弹出编辑就结束、跑回外层）。
        if (FocusMovedToContextMenu(e))
        {
            return;
        }

        CommitEmptyDocumentEdit();
    }
}