using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;

namespace Prt.App.Views;

// 源码面独立查找（DocumentView 的 partial；Ctrl+Shift+F）
// 与文档查找条分开：只搜源码，不联动预览，也不改文档查找条的输入状态。
// 支持区分大小写、即时查找、Enter / Shift+Enter 前后跳转、Esc 关闭、回绕提示与第几处计数。
public partial class DocumentView
{
    /// <summary>打开源码面查找条；文档查找条让位，避免两条同时占同一行。</summary>
    public void ShowSourceFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        SourceFindBar.Visibility = Visibility.Visible;
        SourceFindBox.Focus();
        SourceFindBox.SelectAll();
        RunSourceFind(forward: true, quiet: true, live: false);
    }

    /// <summary>关闭源码面查找条，焦点回到源码栏。</summary>
    public void CloseSourceFind()
    {
        SourceFindBar.Visibility = Visibility.Collapsed;
        Editor.Focus();
    }

    /// <summary>源码面查找条是否展开（自检 / 快捷键分支用）。</summary>
    public bool IsSourceFindOpen => SourceFindBar.Visibility == Visibility.Visible;

    private void OnSourceFindNextClick(object sender, RoutedEventArgs e) => RunSourceFind(forward: true);

    private void OnSourceFindPrevClick(object sender, RoutedEventArgs e) => RunSourceFind(forward: false);

    private void OnSourceFindCloseClick(object sender, RoutedEventArgs e) => CloseSourceFind();

    private void OnSourceFindKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            // 连续按 Enter 应继续跳到下一处，焦点留在查找框里，不回到源码栏。
            RunSourceFind(forward: (Keyboard.Modifiers & ModifierKeys.Shift) == 0, quiet: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseSourceFind();
        }
    }

    private void OnSourceFindTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (IsSourceFindOpen)
        {
            RunSourceFind(forward: true, quiet: true, live: true);
        }
    }

    private void OnSourceFindCriteriaChanged(object sender, RoutedEventArgs e)
    {
        if (IsSourceFindOpen)
        {
            RunSourceFind(forward: true, quiet: true, live: false);
        }
    }

    private void RunSourceFind(bool forward, bool quiet = false, bool live = false)
    {
        var query = SourceFindBox.Text;
        if (string.IsNullOrEmpty(query))
        {
            SourceFindCountText.Text = "输入要查找的内容";
            return;
        }

        var text = Editor.Text;
        var comparison = SourceFindMatchCase.IsChecked == true
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        var hits = CollectSourceHits(text, query, comparison);
        if (hits.Count == 0)
        {
            SourceFindCountText.Text = "未找到";
            return;
        }

        // 即时查找以当前选区起点为锚，边输入边收敛到同一处；按钮 / Enter 则从选区另一端继续。
        var anchor = live
            ? Editor.SelectionStart
            : forward
                ? (Editor.SelectionLength > 0 ? Editor.SelectionStart + Editor.SelectionLength : Editor.CaretIndex)
                : (Editor.SelectionLength > 0 ? Editor.SelectionStart : Editor.CaretIndex);

        var (hitIndex, wrapped) = PickSourceHit(hits, anchor, forward);
        var index = hits[hitIndex];
        Editor.Select(index, query.Length);
        var line = Editor.GetLineIndexFromCharacterIndex(index) + 1;
        Editor.ScrollToLine(line);
        SourceFindCountText.Text = $"第 {line} 行 · 第 {hitIndex + 1}/{hits.Count} 处" + (wrapped ? "（已回绕）" : string.Empty);
        if (!quiet)
        {
            Editor.Focus();
        }
    }

    private static List<int> CollectSourceHits(string text, string query, StringComparison comparison)
    {
        var hits = new List<int>();
        var position = 0;
        while (position <= text.Length - query.Length)
        {
            var index = text.IndexOf(query, position, comparison);
            if (index < 0)
            {
                break;
            }

            hits.Add(index);
            position = index + Math.Max(1, query.Length);
        }

        return hits;
    }

    private static (int Index, bool Wrapped) PickSourceHit(List<int> hits, int anchor, bool forward)
    {
        if (forward)
        {
            var found = hits.FindIndex(hit => hit >= anchor);
            return found >= 0 ? (found, false) : (0, true);
        }

        var previous = hits.FindLastIndex(hit => hit < anchor);
        return previous >= 0 ? (previous, false) : (hits.Count - 1, true);
    }

    internal string SourceFindSummaryForTest => SourceFindCountText.Text;

    internal void ShowSourceFindForTest(string query, bool matchCase = false)
    {
        ShowSourceFind();
        SourceFindMatchCase.IsChecked = matchCase;
        SourceFindBox.Text = query;
        Editor.Select(0, 0);
        RunSourceFind(forward: true, quiet: true, live: false);
    }

    internal bool FindInSourceForTest(bool forward) => FindInSourceForTestCore(forward);

    private bool FindInSourceForTestCore(bool forward)
    {
        RunSourceFind(forward, quiet: true);
        return Editor.SelectionLength > 0;
    }
}