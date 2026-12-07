using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 查找 / 替换（DocumentView 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
//
// P5（§4.8 第 3 行）在这条既有链路上补的是**可视化那半**：
//   · 命中**全部**高亮：预览里凡是含命中的块都上色，当前那一处用更重的底色；
//   · 计数：查找条上显示「第 N / M 处」；
//   · 逐个跳转：源码栏可见时滚源码行，预览可见时滚到命中块（两种模式都动，谁可见就动谁）；
//   · 命中集合随文本 / 针 / 大小写开关变化重算，关掉查找条即清空高亮。
// 匹配与替换本身仍是**纯文本口径**（PrtSearch：普通子串、不引入正则），源码栏与预览共用同一份。
public partial class DocumentView : UserControl
{
    // ─────────────────────────────── 查找 / 替换 ───────────────────────────────

    /// <summary>当前命中的源码区间（全部）。</summary>
    private List<PrtSearch.SearchHit> _findHits = new();

    /// <summary>当前跳到第几处（<see cref="_findHits"/> 的下标；-1 = 没有当前命中）。</summary>
    private int _findCurrent = -1;

    /// <summary>被命中底色覆盖过的容器及其原底色（清空高亮时还原）。</summary>
    private readonly List<(ContentControl Container, Brush? Original)> _findPainted = new();

    /// <summary>命中块底色（浅黄，与块选区的蓝、联动高亮区分开）。</summary>
    private static readonly Brush FindHitBrush = CreateFindBrush(0x38, 0xFF, 0xD5, 0x4F);

    /// <summary>当前那一处命中的底色（更重，便于在"全部命中"里一眼看出跳到哪了）。</summary>
    private static readonly Brush FindCurrentBrush = CreateFindBrush(0x74, 0xFF, 0xA0, 0x00);

    private static Brush CreateFindBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    public void ShowFind(bool replace)
    {
        SourceFindBar.Visibility = Visibility.Collapsed;
        FindBar.Visibility = Visibility.Visible;

        var replaceVisibility = replace ? Visibility.Visible : Visibility.Collapsed;
        ReplaceLabel.Visibility = replaceVisibility;
        ReplaceBox.Visibility = replaceVisibility;
        ReplaceButton.Visibility = replaceVisibility;
        ReplaceAllButton.Visibility = replaceVisibility;

        if (!string.IsNullOrEmpty(Editor.SelectedText) && !Editor.SelectedText.Contains('\n', StringComparison.Ordinal))
        {
            FindBox.Text = Editor.SelectedText;
        }

        FindBox.Focus();
        FindBox.SelectAll();
        RefreshFindHits();
    }

    /// <summary>查找条当前是否打开（快捷键分支据此决定 F3 是"继续查找"还是提示）。</summary>
    internal bool IsFindBarVisible => FindBar.Visibility == Visibility.Visible;

    /// <summary>自检用：当前是否处于就地编辑态（该属性本身是 protected，自检够不着）。</summary>
    internal bool IsInPlaceEditingForTest => IsInPlaceEditing;

    public void HideFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        _findHits = new List<PrtSearch.SearchHit>();
        _findCurrent = -1;
        RestoreFindPaint();
        UpdateFindCountText();
    }

    private StringComparison FindComparison
        => MatchCaseBox.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private bool FindMatchCase => MatchCaseBox.IsChecked == true;

    private void OnFindNextClick(object sender, RoutedEventArgs e) => FindNext();

    private void OnCloseFindClick(object sender, RoutedEventArgs e)
    {
        HideFind();
        FocusEditor();
    }

    /// <summary>查找内容 / 大小写开关变化：重算命中并重上色（不跳转）。</summary>
    private void OnFindCriteriaChanged(object sender, RoutedEventArgs e)
    {
        if (FindBar.Visibility != Visibility.Visible)
        {
            return;
        }

        RefreshFindHits();
    }

    /// <summary>
    /// 重算全部命中、刷新计数与高亮。
    /// <para>重算入口只有三处：打开查找条、改查找内容 / 大小写、源码变化（写回后）。</para>
    /// </summary>
    private void RefreshFindHits()
    {
        var needle = FindBox.Text ?? string.Empty;
        _findHits = PrtSearch.FindAll(Editor.Text, needle, FindMatchCase);

        _findCurrent = _findHits.Count > 0
            ? Math.Clamp(_findCurrent < 0 ? 0 : _findCurrent, 0, _findHits.Count - 1)
            : -1;

        PaintFindHits();
        UpdateFindCountText();
    }

    /// <summary>把"全部命中"画到含命中的块的已实现容器上。</summary>
    private void PaintFindHits()
    {
        RestoreFindPaint();

        if (_findHits.Count == 0)
        {
            return;
        }

        var currentBlock = _findCurrent >= 0 && _findCurrent < _findHits.Count
            ? BlockOfHit(_findHits[_findCurrent])
            : null;

        var painted = new HashSet<ContentControl>();

        for (var i = 0; i < _findHits.Count; i++)
        {
            if (BlockOfHit(_findHits[i]) is not { } block || !TryGetContainerForBlock(block, out var container))
            {
                continue;   // 未实现的容器等滚到视口再补（与块选区同一策略）
            }

            var isCurrent = ReferenceEquals(block, currentBlock);
            if (!painted.Add(container) && !isCurrent)
            {
                continue;
            }

            if (isCurrent)
            {
                // 当前命中优先：同一个容器既要显示"有命中"又要显示"就是这一处"。
                if (!_findPainted.Exists(pair => ReferenceEquals(pair.Container, container)))
                {
                    _findPainted.Add((container, container.Background));
                }

                container.SetCurrentValue(BackgroundProperty, FindCurrentBrush);
                continue;
            }

            if (_findPainted.Exists(pair => ReferenceEquals(pair.Container, container)))
            {
                continue;   // 已被当前命中着色，不再降级
            }

            _findPainted.Add((container, container.Background));
            container.SetCurrentValue(BackgroundProperty, FindHitBrush);
        }
    }

    private void RestoreFindPaint()
    {
        foreach (var (container, original) in _findPainted)
        {
            container.SetCurrentValue(BackgroundProperty, original ?? Brushes.Transparent);
        }

        _findPainted.Clear();
    }

    /// <summary>命中落在哪一块（按命中起点的行号找块）。</summary>
    private PrtBlock? BlockOfHit(PrtSearch.SearchHit hit)
    {
        var (line, _) = TextNavigation.ToLineColumn(Editor.Text, hit.Index);
        return FindBlockAtLine(line);
    }

    private void UpdateFindCountText()
    {
        if (FindBar.Visibility != Visibility.Visible)
        {
            return;
        }

        FindCountText.Text = _findHits.Count == 0
            ? (string.IsNullOrEmpty(FindBox.Text) ? string.Empty : Localizer.T("status.find.nohits"))
            : Localizer.T("status.find.counter", _findCurrent + 1, _findHits.Count);
    }

    private bool FindNext() => FindTo(forward: true);

    /// <summary>跳到下一处 / 上一处（回绕），并按可见的那一侧滚动过去。</summary>
    private bool FindTo(bool forward)
    {
        var needle = FindBox.Text ?? string.Empty;
        if (needle.Length == 0)
        {
            return false;
        }

        if (_findHits.Count == 0)
        {
            RefreshFindHits();
        }

        if (_findHits.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.find.notfound", needle));
            return false;
        }

        // 以"当前光标处"为基准找下一处；没有当前命中时从头开始。
        var from = _findCurrent >= 0 && _findCurrent < _findHits.Count
            ? (forward ? _findHits[_findCurrent].End : _findHits[_findCurrent].Index)
            : Math.Clamp(Editor.CaretIndex, 0, Editor.Text.Length);

        _findCurrent = PrtSearch.NextHitIndex(_findHits, from, forward);
        if (_findCurrent < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.find.notfound", needle));
            return false;
        }

        var hit = _findHits[_findCurrent];
        var (line, _) = TextNavigation.ToLineColumn(Editor.Text, hit.Index);

        if (IsSourcePaneVisible)
        {
            FocusEditor();
            Editor.Select(hit.Index, hit.Length);
            Editor.ScrollToLine(line);
        }
        else
        {
            // 可视化模式（源码栏不可见）：只挪源码选区、不抢焦点，把预览滚到命中块。
            Editor.Select(hit.Index, hit.Length);
        }

        // 预览可见（可视化模式或分栏）时，把命中块滚进视口并重上色（当前那处更重）。
        if (Preview.Visibility == Visibility.Visible)
        {
            if (BlockOfHit(hit) is { } block)
            {
                ScrollToBlock(block);
            }
        }

        PaintFindHits();
        UpdateFindCountText();
        StatusMessage?.Invoke(this, Localizer.T("status.find.hits", _findCurrent + 1, _findHits.Count));
        return true;
    }

    private void OnReplaceClick(object sender, RoutedEventArgs e)
    {
        var needle = FindBox.Text ?? string.Empty;
        if (needle.Length == 0)
        {
            return;
        }

        if (Editor.SelectionLength == needle.Length
            && string.Equals(Editor.SelectedText, needle, FindComparison))
        {
            var caret = Editor.CaretIndex;
            var replacement = ReplaceBox.Text ?? string.Empty;
            Editor.SelectedText = replacement;
            Editor.CaretIndex = caret + replacement.Length;
        }

        RefreshFindHits();
        FindTo(forward: true);
    }

    private void OnReplaceAllClick(object sender, RoutedEventArgs e)
    {
        var needle = FindBox.Text ?? string.Empty;
        if (needle.Length == 0)
        {
            return;
        }

        var replacement = ReplaceBox.Text ?? string.Empty;
        var updated = PrtSearch.ReplaceAll(Editor.Text, needle, replacement, FindMatchCase, out var count);
        if (count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.find.noreplace"));
            return;
        }

        // 一次性写入（一步撤销），随后重算命中——替换后命中集合必须跟着变。
        Editor.Select(0, Editor.Text.Length);
        Editor.SelectedText = updated;
        _debounce.Stop();
        Reparse();
        RefreshFindHits();
        StatusMessage?.Invoke(this, Localizer.T("status.find.replaced", count));
    }

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+F / Ctrl+H / Ctrl+L 由主窗口统一分发（这里只处理 F3 继续查找）。
        if (e.KeyboardDevice.Modifiers == ModifierKeys.None && e.Key == Key.F3)
        {
            FindNext();
            e.Handled = true;
        }
    }

    // ─────────────────────────────── 自检钩子 ───────────────────────────────

    /// <summary>自检用：等价于打开查找条并填好查找内容（不点按钮）。</summary>
    internal void ShowFindForTest(string needle, bool replace = false, bool matchCase = false)
    {
        ShowFind(replace);
        MatchCaseBox.IsChecked = matchCase;
        FindBox.Text = needle;
        RefreshFindHits();
    }

    /// <summary>自检用：命中数与当前序号（1 起；没有当前命中时为 0）。</summary>
    internal (int Count, int Current) FindStateForTest => (_findHits.Count, _findCurrent + 1);

    /// <summary>自检用：查找条上的计数文本。</summary>
    internal string FindCountTextForTest => FindCountText.Text;

    /// <summary>自检用：被命中底色覆盖的容器数（"全部命中高亮"的可见证据）。</summary>
    internal int FindHighlightedContainerCountForTest => _findPainted.Count;

    /// <summary>自检用：跳到下一处 / 上一处。</summary>
    internal bool FindNextForTest() => FindTo(forward: true);

    /// <summary>自检用：全部替换（等价于点「全部替换」）。</summary>
    internal void ReplaceAllForTest() => OnReplaceAllClick(this, new RoutedEventArgs());

    /// <summary>自检用：关闭查找条。</summary>
    internal void HideFindForTest() => HideFind();
}
