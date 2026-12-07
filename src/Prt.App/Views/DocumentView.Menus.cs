using System.Windows;
using System.Windows.Controls;
using Prt.App.Services;

namespace Prt.App.Views;

// 编辑器右键菜单与行级操作（DocumentView 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class DocumentView : UserControl
{
    // ─────────────────────────────── 编辑器右键菜单 ───────────────────────────────

    /// <summary>
    /// 构建源码编辑器的右键菜单。
    /// <para>
    /// 源码阅读只允许手动写源码，故菜单只保留文本编辑五项：
    /// 撤销、重做、剪切、复制、粘贴。不再提供「选中整行」「这一行（可视编辑）」
    /// 与「插入框」等块级改写入口——那些属于可视化模式的职责。
    /// </para>
    /// </summary>
    private void BuildEditorContextMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.undo"), "Ctrl+Z", () => Undo()));
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.redo"), "Ctrl+Y", () => Redo()));
        menu.Items.Add(new Separator());

        _cutItem = CreateCommandItem(Localizer.T("menu.edit.cut"), "Ctrl+X", () => Cut());
        _copyItem = CreateCommandItem(Localizer.T("menu.edit.copy"), "Ctrl+C", () => Copy());
        _pasteItem = CreateCommandItem(Localizer.T("menu.edit.paste"), "Ctrl+V", () => Paste());
        menu.Items.Add(_cutItem);
        menu.Items.Add(_copyItem);
        menu.Items.Add(_pasteItem);

        menu.Opened += OnEditorContextMenuOpened;
        _contextMenu = menu;
        Editor.ContextMenu = menu;
    }

    private void OnEditorContextMenuOpened(object sender, RoutedEventArgs e)
    {
        var hasSelection = Editor.SelectionLength > 0;

        if (_cutItem is not null)
        {
            _cutItem.IsEnabled = hasSelection;
        }
        if (_copyItem is not null)
        {
            _copyItem.IsEnabled = hasSelection;
        }
        if (_pasteItem is not null)
        {
            // 这里**不再**探测剪贴板。
            // 旧写法是 Clipboard.ContainsText()——那也是对系统剪贴板的读取（DEV-04），
            // 按 3.8 属绕开 SRT；而每开一次右键菜单申报一次，用户只给了单次许可时
            // 会变成"右键一次弹一次窗"。改为让菜单项恒可用：粘贴时由 SRT 申报，
            // 剪贴板没有文本就安静地什么都不做（见 DocumentView.Paste），
            // 既不误报"删掉选中内容"，也没有未申报的剪贴板访问。
            _pasteItem.IsEnabled = true;
        }
    }

    private static MenuItem CreateCommandItem(string header, string gesture, Action action)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture };
        item.Click += (_, _) => action();
        return item;
    }

    private MenuItem BuildSnippetGroup(string group, string header)
    {
        var root = new MenuItem { Header = header };
        foreach (var snippet in PrtSnippets.InGroup(group))
        {
            var item = new MenuItem
            {
                Header = snippet.Label,
                InputGestureText = snippet.Gesture,
            };
            var id = snippet.Id;
            item.Click += (_, _) => ApplySnippet(id);
            root.Items.Add(item);
        }

        return root;
    }

    /// <summary>
    /// 选区（无选区时为光标所在行）整体缩进 / 反缩进。
    /// <para>
    /// 与预览右键菜单的「提高 / 降低层级」走**同一个** <see cref="BlockEdit.Indent"/>：
    /// 源码栏与可视化模式在这件事上只有一处实现，不会"一边能做、一边做不到"。
    /// </para>
    /// </summary>
    internal void ApplyBlockIndent(bool deeper)
    {
        var text = Editor.Text;
        var (start, length) = Editor.SelectionLength > 0
            ? PrtSnippets.ExpandToWholeLines(text, Editor.SelectionStart, Editor.SelectionLength)
            : PrtSnippets.WholeLineRange(text, Editor.CaretIndex);

        if (length <= 0)
        {
            return;
        }

        var source = text.Substring(start, length);
        var updated = BlockEdit.Indent(source, deeper);
        if (string.Equals(updated, source, StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(this, deeper ? Localizer.T("status.menus.innermost") : Localizer.T("status.menus.outermost"));
            return;
        }

        ApplyEdit(new EditResult(start, length, updated, start, updated.Length));
        StatusMessage?.Invoke(this, deeper ? Localizer.T("status.menus.indented") : Localizer.T("status.menus.outdented"));
    }

    /// <summary>把光标所在行换成目标形态（单行可视编辑的入口）。</summary>
    internal void ApplyLineKind(LineKind kind)
    {
        FocusEditor();

        var result = LineEdit.Apply(Editor.Text, Editor.CaretIndex, kind);
        if (result is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.menus.alreadyform"));
            return;
        }

        ApplyEdit(result.Value);
        StatusMessage?.Invoke(this, Localizer.T("status.menus.linechanged", Label(kind)));
    }

    /// <summary>整行上移 / 下移。</summary>
    internal void ApplyLineMove(int delta)
    {
        FocusEditor();

        var result = LineEdit.MoveLine(Editor.Text, Editor.CaretIndex, delta);
        if (result is null)
        {
            StatusMessage?.Invoke(this, delta < 0 ? Localizer.T("status.menus.firstline") : Localizer.T("status.menus.lastline"));
            return;
        }

        ApplyEdit(result.Value);
        StatusMessage?.Invoke(this, delta < 0 ? Localizer.T("status.menus.linemovedup") : Localizer.T("status.menus.linemovedown"));
    }

    /// <summary>把一次「替换区间 + 之后的选区」写入编辑器（保留撤销栈）。</summary>
    private void ApplyEdit(EditResult result)
    {
        Editor.Select(result.Start, result.Length);
        Editor.SelectedText = result.Text;
        Editor.Select(result.SelectionStart, result.SelectionLength);
        // 焦点按当前视图模式落位：源码栏不可见（可视化模式）时留在预览，不落进看不见的文本框。
        FocusEditor();

        if (IsSourcePaneVisible)
        {
            var (line, _) = TextNavigation.ToLineColumn(Editor.Text, result.SelectionStart);
            Editor.ScrollToLine(Math.Max(1, line));
        }

        RestartDebounce();
    }

    private static string Label(LineKind kind) => kind switch
    {
        LineKind.Heading1 => Localizer.T("menu.kind.heading1"),
        LineKind.Heading2 => Localizer.T("menu.kind.heading2"),
        LineKind.Heading3 => Localizer.T("menu.kind.heading3"),
        LineKind.Heading4 => Localizer.T("menu.kind.heading4"),
        LineKind.Heading5 => Localizer.T("menu.kind.heading5"),
        LineKind.Heading6 => Localizer.T("menu.kind.heading6"),
        LineKind.Bullet => Localizer.T("menu.kind.bullet"),
        LineKind.Ordered => Localizer.T("menu.kind.ordered"),
        LineKind.Task => Localizer.T("menu.kind.task"),
        LineKind.Quote => Localizer.T("menu.kind.quote"),
        LineKind.Code => Localizer.T("menu.kind.code.source"),
        _ => Localizer.T("menu.kind.plain"),
    };

    /// <summary>选中光标 / 选区所在的整行（含行尾换行，便于整行剪切与加块）。</summary>
    public void SelectCurrentLine()
    {
        FocusEditor();

        var text = Editor.Text;
        var (start, length) = Editor.SelectionLength > 0
            ? PrtSnippets.ExpandToWholeLines(text, Editor.SelectionStart, Editor.SelectionLength)
            : PrtSnippets.WholeLineRange(text, Editor.CaretIndex);

        Editor.Select(start, length);
        FocusEditor();

        var (line, _) = TextNavigation.ToLineColumn(text, start);
        if (IsSourcePaneVisible)
        {
            Editor.ScrollToLine(Math.Max(1, line));
        }

        StatusMessage?.Invoke(this, Localizer.T("status.menus.lineselected", line));
    }

    /// <summary>
    /// 插入片段：有选区则包裹选中内容，无选区则在光标处插入骨架。
    /// </summary>
    public void ApplySnippet(string snippetId)
    {
        var snippet = PrtSnippets.ById(snippetId);
        if (snippet is null)
        {
            return;
        }

        FocusEditor();

        var result = Editor.SelectionLength > 0
            ? PrtSnippets.WrapSelection(Editor.Text, Editor.SelectionStart, Editor.SelectionLength, snippet)
            : PrtSnippets.InsertSnippet(Editor.Text, Editor.CaretIndex, snippet);

        // 通过「选中 → 替换选中」写入，保留文本框自身的撤销 / 重做栈。
        Editor.Select(result.Start, result.Length);
        Editor.SelectedText = result.Text;
        Editor.Select(result.SelectionStart, result.SelectionLength);
        FocusEditor();   // 焦点按模式落位：可视化模式下留在预览，不落进看不见的源码栏

        var (line, _) = TextNavigation.ToLineColumn(Editor.Text, result.SelectionStart);
        Editor.ScrollToLine(Math.Max(1, line));

        StatusMessage?.Invoke(this, Localizer.T("status.menus.inserted", snippet.Label));
        RestartDebounce();
    }
}
