using System;
using System.Windows;

namespace Prt.App.Views;

// 源码面独立查找（DocumentView 的 partial；Ctrl+Shift+F）
// 与文档查找条分开：只搜源码，不联动预览，也不改文档查找条的输入状态。
public partial class DocumentView
{
    /// <summary>打开源码面查找条；文档查找条让位，避免两条同时占同一行。</summary>
    public void ShowSourceFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        SourceFindBar.Visibility = Visibility.Visible;
        SourceFindBox.Focus();
        SourceFindBox.SelectAll();
        FindInSource(forward: true, quiet: true);
    }

    /// <summary>关闭源码面查找条，焦点回到源码栏。</summary>
    public void CloseSourceFind()
    {
        SourceFindBar.Visibility = Visibility.Collapsed;
        Editor.Focus();
    }

    /// <summary>源码面查找条是否展开（自检 / 快捷键分支用）。</summary>
    public bool IsSourceFindOpen => SourceFindBar.Visibility == Visibility.Visible;

    private void OnSourceFindNextClick(object sender, RoutedEventArgs e) => FindInSource(forward: true);

    private void OnSourceFindPrevClick(object sender, RoutedEventArgs e) => FindInSource(forward: false);

    private void OnSourceFindCloseClick(object sender, RoutedEventArgs e) => CloseSourceFind();

    private void FindInSource(bool forward, bool quiet = false)
    {
        var query = SourceFindBox.Text;
        if (string.IsNullOrEmpty(query))
        {
            SourceFindCountText.Text = "输入要查找的内容";
            return;
        }

        var text = Editor.Text;
        var start = Editor.SelectionLength > 0
            ? (forward ? Editor.SelectionStart + Editor.SelectionLength : Editor.SelectionStart - 1)
            : Editor.CaretIndex;
        start = Math.Clamp(start, 0, text.Length);

        // 先按当前方向找；到边界回绕一次，符合桌面编辑器的肌肉记忆。
        var index = forward
            ? text.IndexOf(query, start, StringComparison.CurrentCultureIgnoreCase)
            : text.LastIndexOf(query, Math.Max(0, start), StringComparison.CurrentCultureIgnoreCase);
        if (index < 0)
        {
            index = forward
                ? text.IndexOf(query, 0, StringComparison.CurrentCultureIgnoreCase)
                : text.LastIndexOf(query, text.Length - 1, StringComparison.CurrentCultureIgnoreCase);
        }

        if (index < 0)
        {
            SourceFindCountText.Text = "未找到";
            return;
        }

        Editor.Select(index, query.Length);
        var line = Editor.GetLineIndexFromCharacterIndex(index) + 1;
        Editor.ScrollToLine(line);
        SourceFindCountText.Text = $"第 {line} 行";
        if (!quiet)
        {
            Editor.Focus();
        }
    }
}
