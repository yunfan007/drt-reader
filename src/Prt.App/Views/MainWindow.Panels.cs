using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Prt.App.Models;
using Prt.App.Services;
using Prt.Core.Diagnostics;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using StructLayoutKind = System.Runtime.InteropServices.LayoutKind;

namespace Prt.App.Views;

// 目录面板与诊断面板（MainWindow 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class MainWindow : Window
{
    /// <summary>诊断面板当前的过滤档位（切换标签、重新解析都沿用）。</summary>
    private ProblemFilter _problemFilter = ProblemFilter.All;

    /// <summary>当前面板上的行（过滤后的快照；F8 与复制都以它为准）。</summary>
    private IReadOnlyList<ProblemItem> _problemItems = Array.Empty<ProblemItem>();

    /// <summary>宿主正在执行跨标签跳转时，屏蔽 ListBox 因重建 ItemsSource 触发的重入导航。</summary>
    private bool _suppressProblemNavigation;

    // ─────────────────────────────── 面板 ───────────────────────────────

    private void ApplyOutlineVisibility()
    {
        var show = ShowOutlineMenuItem.IsChecked == true;
        OutlinePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        OutlineSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        OutlineColumn.Width = show ? new GridLength(OutlineWidth) : new GridLength(0);
        OutlineSplitterColumn.Width = show ? GridLength.Auto : new GridLength(0);
    }

    private void ApplyProblemsVisibility()
    {
        var show = ShowProblemsMenuItem.IsChecked == true;
        ProblemsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ProblemsSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ProblemsColumn.Width = show ? new GridLength(ProblemsWidth) : new GridLength(0);
        ProblemsSplitterColumn.Width = show ? GridLength.Auto : new GridLength(0);
    }

    private void UpdateOutline() => _ = RebuildOutlineAsync();

    /// <summary>
    /// 后台重新构建侧边栏大纲（先显示占位、再计算后填入）。<c>UpdateOutline</c> 被普通方法调用、
    /// 不是事件处理器，故不能是 <c>async void</c>——按锚点 D-22，非事件处理器的异步方法必须是
    /// <c>async Task</c>，这里由同名的同步入口 fire-and-forget 触发。
    /// </summary>
    private async Task RebuildOutlineAsync()
    {
        var entry = ActiveEntry;
        if (entry is null)
        {
            OutlineTree.ItemsSource = null;
            return;
        }

        // 解析仍在途（结构/标题结果未就绪）：切到「计算中」占位，待完成后再填真实大纲。
        // 这保证打开大文档时侧边栏先显示占位、后台计算完成后再更新，而非卡住等待。
        if (entry.View.IsParseInProgress)
        {
            OutlineTree.ItemsSource = new[] { OutlineComputingNode() };
            return;
        }

        var toc = entry.View.Toc;
        if (toc.Count == 0)
        {
            OutlineTree.ItemsSource = new[]
            {
                new OutlineNode { Header = "(无标题层级)", IsPlaceholder = true },
            };
            return;
        }

        try
        {
            // 先给占位（避免旧大纲残留到新结果就绪的空白），再在后台构建节点。
            OutlineTree.ItemsSource = new[] { OutlineComputingNode() };
            var snapshotToc = toc;
            var nodes = await Task.Run(() => BuildOutlineNodes(snapshotToc));

            // 计算期间可能切换了标签 / 又发起了新的解析（结果已被替换）：本次结果不再适用就丢弃。
            var latest = ActiveEntry;
            if (latest is null || !ReferenceEquals(latest, entry) || !ReferenceEquals(latest.View.Toc, toc))
            {
                return;
            }

            OutlineTree.ItemsSource = nodes;
        }
        catch
        {
            // fire-and-forget 防火墙：后台构建失败时不崩界面，占位转成「目录不可用」的静态提示。
            OutlineTree.ItemsSource = new[] { new OutlineNode { Header = "(目录构建失败)", IsPlaceholder = true } };
        }
    }

    /// <summary>解析开始时立即把大纲切到「计算中」占位，提供先显示、后计算的即时反馈。</summary>
    private void OnViewParseStarted(TabEntry entry)
    {
        if (ReferenceEquals(entry, ActiveEntry))
        {
            OutlineTree.ItemsSource = new[] { OutlineComputingNode() };
        }
    }

    /// <summary>「正在计算目录…」占位节点：渲染为禁用，示意大纲数据在后台准备中。</summary>
    private static OutlineNode OutlineComputingNode()
        => new() { Header = "正在计算目录…", IsPlaceholder = true };

    /// <summary>大纲条目数不超过该值时默认全部展开；超过则只展开前两级，保持超大文档的大纲可用。</summary>
    internal const int OutlineExpandAllLimit = 300;

    /// <summary>
    /// 把扁平目录还原为层级大纲节点（用于侧边栏大纲的虚拟化绑定）。
    /// </summary>
    internal static IReadOnlyList<OutlineNode> BuildOutlineNodes(IReadOnlyList<TocEntry> entries)
    {
        var expandAll = entries.Count <= OutlineExpandAllLimit;
        var roots = new List<OutlineNode>();
        var stack = new List<(int Level, OutlineNode Node)>();

        foreach (var tocEntry in entries)
        {
            var level = Math.Max(1, tocEntry.Level);
            var node = new OutlineNode
            {
                Header = string.IsNullOrWhiteSpace(tocEntry.Number)
                    ? (string.IsNullOrWhiteSpace(tocEntry.Title) ? "(无标题)" : tocEntry.Title)
                    : tocEntry.Number + " " + tocEntry.Title,
                Level = level,
                IsSection = tocEntry.IsSection,
                Source = tocEntry.Source,
                IsExpanded = expandAll || level <= 2,
                Children = new List<OutlineNode>(),
            };

            while (stack.Count > 0 && stack[^1].Level >= level)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (stack.Count == 0)
            {
                roots.Add(node);
            }
            else
            {
                stack[^1].Node.Children.Add(node);
            }

            stack.Add((level, node));
        }

        return roots;
    }

    private void UpdateProblems()
    {
        // XAML 初始化阶段 ComboBox 会先触发一次 SelectionChanged，此时同名的兄弟控件还没赋值。
        if (ProblemCountText is null || ProblemsList is null || ProblemsEmptyText is null)
        {
            return;
        }

        var sources = _entries.Select(entry =>
        {
            var (fileLabel, groupLabel) = ProblemLabels(entry);
            return (FileLabel: fileLabel, GroupLabel: groupLabel,
                Diagnostics: (IEnumerable<Diagnostic>?)entry.View.Diagnostics, Owner: (object?)entry);
        }).ToList();

        var selected = ProblemsList.SelectedItem as ProblemItem;
        _problemItems = ProblemList.BuildAcross(sources, _problemFilter);
        var view = new ListCollectionView(_problemItems.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProblemItem.GroupLabel)));

        // 重建列表期间必须屏蔽 SelectionChanged：ItemsSource 赋值会按当前项自动选中首条，
        // 若不屏蔽，后台标签页的一次解析刷新就会把用户强行切到别的标签页。
        var previousSuppress = _suppressProblemNavigation;
        _suppressProblemNavigation = true;
        try
        {
            ProblemsList.ItemsSource = view;
            ProblemsList.SelectedItem = selected is null
                ? null
                : _problemItems.FirstOrDefault(item => SameProblem(item, selected));
        }
        finally
        {
            _suppressProblemNavigation = previousSuppress;
        }

        var (errors, warnings, infos) = ProblemList.Count(
            sources.SelectMany(source => source.Diagnostics ?? Enumerable.Empty<Diagnostic>()));
        ProblemCountText.Text = Localizer.T("panel.problems.count", errors, warnings, infos);
        ProblemCountText.ToolTip = ProblemCountTooltip(sources);

        var total = errors + warnings + infos;
        ProblemsEmptyText.Text = total == 0
            ? Localizer.T("panel.problems.empty")
            : Localizer.T("panel.problems.empty.filtered");
        ProblemsEmptyText.Visibility = _problemItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ProblemsList.Visibility = _problemItems.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>文件名用于标准单行文本；分组标题优先用文档显示名，让多个未命名标签页各成一组。</summary>
    private static (string FileLabel, string GroupLabel) ProblemLabels(TabEntry entry)
    {
        var path = entry.Model.FilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return ("<内存>", entry.Model.DisplayTitle);
        }

        var name = Path.GetFileName(path);
        return (name, name);
    }

    /// <summary>诊断计数悬停提示：单标签显示文件全路径；多标签列出有诊断的文档名。</summary>
    private string? ProblemCountTooltip(
        IReadOnlyList<(string FileLabel, string GroupLabel, IEnumerable<Diagnostic>? Diagnostics, object? Owner)> sources)
    {
        if (_entries.Count <= 1)
        {
            return ActiveEntry?.Model.FilePath is { Length: > 0 } file
                ? Localizer.T("panel.problems.file", file)
                : null;
        }

        var labels = sources.Where(source => source.Diagnostics is not null && source.Diagnostics.Any())
            .Select(source => source.GroupLabel).Distinct(StringComparer.Ordinal).ToList();
        return labels.Count == 0 ? null : string.Join(Environment.NewLine, labels);
    }

    /// <summary>从当前选中项跳到下一条（<paramref name="delta"/> 为 +1）或上一条（-1），到头回绕。</summary>
    private void NavigateProblem(int delta)
    {
        if (_problemItems.Count == 0)
        {
            SetStatus(Localizer.T("panel.problems.none"));
            return;
        }

        if (ShowProblemsMenuItem.IsChecked != true)
        {
            ShowProblemsMenuItem.IsChecked = true;
            ApplyProblemsVisibility();
            PersistUiSettings();
        }

        var current = ProblemsList.SelectedItem as ProblemItem;
        var currentIndex = current is null ? -1 : IndexOfProblem(current);
        var index = ProblemList.NextIndex(_problemItems, currentIndex, delta);
        NavigateToProblem(_problemItems[index]);
        ProblemsList.Focus();
    }

    /// <summary>在汇总列表里按「同属主 + 同诊断」找当前对象的序号；刷新后对象重建也能对上。</summary>
    private int IndexOfProblem(ProblemItem item)
    {
        for (var i = 0; i < _problemItems.Count; i++)
        {
            if (SameProblem(_problemItems[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool SameProblem(ProblemItem left, ProblemItem right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return ReferenceEquals(left.Owner, right.Owner)
               && (ReferenceEquals(left.Diagnostic, right.Diagnostic)
                   || (left.Line == right.Line && left.Column == right.Column
                       && left.Severity == right.Severity && left.Code == right.Code
                       && left.Message == right.Message));
    }

    /// <summary>
    /// 跳到一条诊断：条目属于其它标签页时先切换标签（触发面板重建），再在新列表里找回同一条并定位源码。
    /// 全程屏蔽 ListBox 的 SelectionChanged 重入，保证只导航一次。
    /// </summary>
    private void NavigateToProblem(ProblemItem item)
    {
        if (_suppressProblemNavigation)
        {
            return;
        }

        _suppressProblemNavigation = true;
        try
        {
            if (item.Owner is TabEntry owner && !ReferenceEquals(owner, ActiveEntry)
                && Tabs.Items.Contains(owner.Item))
            {
                Tabs.SelectedItem = owner.Item;
            }

            var live = _problemItems.FirstOrDefault(candidate => SameProblem(candidate, item)) ?? item;
            ProblemsList.SelectedItem = live;
            ProblemsList.ScrollIntoView(live);
            if (live.Owner is TabEntry target)
            {
                target.View.NavigateTo(live.Line, live.Column);
            }
            else
            {
                ActiveView?.NavigateTo(live.Line, live.Column);
            }
        }
        finally
        {
            _suppressProblemNavigation = false;
        }
    }

    private void OnProblemFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProblemFilterBox?.SelectedItem is ComboBoxItem { Tag: string tag }
            && Enum.TryParse<ProblemFilter>(tag, ignoreCase: true, out var filter)
            && Enum.IsDefined(filter))
        {
            if (_problemFilter == filter)
            {
                return;
            }

            _problemFilter = filter;
            UpdateProblems();
            PersistUiSettings();
        }
    }

    /// <summary>把设置中的过滤档位收敛为合法枚举值；任何非法值回退到全部。</summary>
    internal static ProblemFilter ParseProblemFilter(string? text)
        => Enum.TryParse<ProblemFilter>(text, ignoreCase: true, out var filter) && Enum.IsDefined(filter)
            ? filter
            : ProblemFilter.All;

    /// <summary>把下拉框选中项同步到当前过滤档位（不通过事件再次持久化）。</summary>
    private void SelectProblemFilterItem()
    {
        if (ProblemFilterBox is null)
        {
            return;
        }

        for (var i = 0; i < ProblemFilterBox.Items.Count; i++)
        {
            if (ProblemFilterBox.Items[i] is ComboBoxItem { Tag: string tag }
                && string.Equals(tag, _problemFilter.ToString(), StringComparison.Ordinal))
            {
                ProblemFilterBox.SelectedIndex = i;
                return;
            }
        }
    }

    private void OnProblemSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProblemNavigation)
        {
            return;
        }

        if (ProblemsList.SelectedItem is ProblemItem item)
        {
            NavigateToProblem(item);
        }
    }

    private void OnProblemsListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && ProblemsList.SelectedItem is ProblemItem item)
        {
            e.Handled = true;
            NavigateToProblem(item);
        }
    }

    private void OnCopyProblemClick(object sender, RoutedEventArgs e) => CopyProblems(all: false);

    private void OnCopyAllProblemsClick(object sender, RoutedEventArgs e) => CopyProblems(all: true);

    private void CopyProblems(bool all)
    {
        var items = all
            ? _problemItems
            : ProblemsList.SelectedItem is ProblemItem selected
                ? new[] { selected }
                : Array.Empty<ProblemItem>();

        if (items.Count == 0)
        {
            SetStatus(Localizer.T("panel.problems.none"));
            return;
        }

        var text = string.Join(Environment.NewLine, items.Select(item => item.StandardText));
        try
        {
            Clipboard.SetText(text);
            SetStatus(Localizer.T("panel.problems.copied", items.Count));
        }
        catch (Exception)
        {
            // 剪贴板被别的进程占用时不让界面崩：状态栏说明这次没复制成。
            SetStatus(Localizer.T("status.clip.denied"));
        }
    }

    private void OnStatusDiagnosticClick(object sender, MouseButtonEventArgs e)
    {
        if (ShowProblemsMenuItem.IsChecked != true)
        {
            ShowProblemsMenuItem.IsChecked = true;
            ApplyProblemsVisibility();
            PersistUiSettings();
        }

        UpdateProblems();
        ProblemsList.Focus();
        if (ProblemsList.SelectedIndex < 0 && _problemItems.Count > 0)
        {
            ProblemsList.SelectedIndex = 0;
        }
    }

    /// <summary>Ctrl+Shift+M：开关诊断面板；打开时把焦点交给列表。</summary>
    private void ToggleProblemsPanel()
    {
        ShowProblemsMenuItem.IsChecked = ShowProblemsMenuItem.IsChecked != true;
        ApplyProblemsVisibility();
        PersistUiSettings();
        if (ShowProblemsMenuItem.IsChecked == true)
        {
            UpdateProblems();
            ProblemsList.Focus();
        }
    }

    private void UpdateStatusBar()
    {
        var entry = ActiveEntry;
        if (entry is null)
        {
            StatusPositionText.Text = "—";
            StatusLengthText.Text = "—";
            StatusModeText.Text = ModeLabel(_viewMode);
            StatusDiagnosticText.Text = Localizer.T("status.diagnostics", 0, 0);
            return;
        }

        var (line, column) = entry.View.CaretPosition;
        StatusPositionText.Text = Localizer.T("status.position", line, column);
        StatusLengthText.Text = Localizer.T(
            "status.stats",
            entry.View.CharacterCount,
            DocumentStats.CountLines(entry.View.Text),
            DocumentStats.CountWords(entry.View.Text));
        StatusModeText.Text = ModeLabel(_viewMode) + " · " + entry.View.ResolvedPreviewTheme;

        var computation = entry.View.HasUnsupportedComputation ? Localizer.T("status.comp.degraded") : string.Empty;
        var (errors, warnings, _) = ProblemList.Count(entry.View.Diagnostics);
        StatusDiagnosticText.Text = Localizer.T("status.diagnostics", errors, warnings) + computation;
    }

    private static string ModeLabel(ViewMode mode) => mode switch
    {
        ViewMode.EditorOnly => Localizer.T("toolbar.mode.source"),
        ViewMode.PreviewOnly => Localizer.T("toolbar.mode.preview"),
        _ => Localizer.T("toolbar.mode.split"),
    };

    private void UpdateWindowTitle()
    {
        var entry = ActiveEntry;
        var app = Localizer.T("app.name");
        Title = entry is null ? app : $"{entry.Model.DisplayTitle} — {app}";
        TitleBarText.Text = Title;
    }

    private void SetStatus(string message) => StatusMessageText.Text = message;

    /// <summary>
    /// 启动时把"审计降级"提示**一次**（缺陷 C 的可见出口）：状态栏常驻一句 + 一次性对话框。
    /// 只由 <c>App.OnStartup</c> 在窗口 Show 之后调用——不轮询、不重复弹、不拦启动。
    /// </summary>
    /// <param name="message">由 <c>AuditStore.DescribeDegradation</c> 生成的一句话事实。</param>
    internal void ShowAuditDegradedNotice(string message)
    {
        SetStatus("安全审计降级：" + message);
        MessageBox.Show(
            this,
            message + "\n\n写不进去的记录没有丢：它们留在待写队列里，通道恢复后会自动补写；"
                   + "本会话的失败次数还会作为一条 audit-degradation-summary 记录写进审计日志，可在安全中心导出。",
            "DRT 阅读器 · 安全审计降级",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void OnOutlineMenuClick(object sender, RoutedEventArgs e)
    {
        ApplyOutlineVisibility();
        PersistUiSettings();
    }

    private void OnOutlineButtonClick(object sender, RoutedEventArgs e)
    {
        ShowOutlineMenuItem.IsChecked = ShowOutlineMenuItem.IsChecked != true;
        ApplyOutlineVisibility();
        PersistUiSettings();
    }

    private void OnProblemsMenuClick(object sender, RoutedEventArgs e)
    {
        ApplyProblemsVisibility();
        PersistUiSettings();
    }

    private void OnProblemsButtonClick(object sender, RoutedEventArgs e)
    {
        ShowProblemsMenuItem.IsChecked = ShowProblemsMenuItem.IsChecked != true;
        ApplyProblemsVisibility();
        PersistUiSettings();
    }

    private void OnOutlineSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is OutlineNode { Source: not null } node)
        {
            ActiveView?.ScrollToBlock(node.Source);
        }
    }

    private void OnProblemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ProblemsList.SelectedItem is ProblemItem item)
        {
            NavigateToProblem(item);
        }
    }
}

