using System.Windows;
using Prt.App.Models;
using Prt.App.Services;

namespace Prt.App.Views;

// 已关闭标签页的重新打开（MainWindow 的 partial）。
public partial class MainWindow
{
    private const int MaxClosedTabs = 12;

    private sealed record ClosedTabSnapshot(string? FilePath, string? Text, int UntitledIndex, bool WasDirty);

    private readonly List<ClosedTabSnapshot> _closedTabs = [];

    /// <summary>记下刚关闭的标签：已落盘只留路径（重开时重新读盘），未命名保留正文快照。</summary>
    private void PushClosedTab(DocumentTab model)
    {
        var snapshot = model.FilePath is null
            ? new ClosedTabSnapshot(null, model.Text, model.UntitledIndex, model.IsDirty)
            : new ClosedTabSnapshot(model.FilePath, null, 0, false);
        _closedTabs.Add(snapshot);
        if (_closedTabs.Count > MaxClosedTabs)
        {
            _closedTabs.RemoveAt(0);
        }
    }

    private void OnReopenClosedClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ReopenClosedTabAsync), () => ReopenClosedTabAsync());

    /// <summary>重新打开最近关闭的一个标签；已落盘文件读盘重开，未命名恢复关闭前正文与脏标记。</summary>
    private async Task ReopenClosedTabAsync()
    {
        if (_closedTabs.Count == 0)
        {
            SetStatus(Localizer.T("status.reopen.none"));
            return;
        }

        var snapshot = _closedTabs[^1];
        if (snapshot.FilePath is not null)
        {
            if (!await OpenPathAsync(snapshot.FilePath, quiet: false, rememberRecent: false))
            {
                SetStatus(Localizer.T("status.reopen.failed", snapshot.FilePath));
                return;
            }

            _closedTabs.RemoveAt(_closedTabs.Count - 1);
            SetStatus(Localizer.T("status.reopen.done", FileService.DisplayName(snapshot.FilePath)));
            return;
        }

        if (!RemoveEmptyPlaceholder() && !EnsureTabSlot())
        {
            return;
        }

        var model = new DocumentTab
        {
            Text = snapshot.Text ?? string.Empty,
            UntitledIndex = snapshot.UntitledIndex > 0 ? snapshot.UntitledIndex : ++_untitledCounter,
        };
        if (model.UntitledIndex > _untitledCounter)
        {
            _untitledCounter = model.UntitledIndex;
        }

        var entry = AddTab(model);
        if (snapshot.WasDirty)
        {
            entry.View.MarkDirty();
        }

        _closedTabs.RemoveAt(_closedTabs.Count - 1);
        SetStatus(Localizer.T("status.reopen.done", model.Title));
    }

    /// <summary>若当前只剩一个干净的空未命名标签，替它腾出位置（重新打开时不必多留一个空白页）。</summary>
    private bool RemoveEmptyPlaceholder()
    {
        if (_entries.Count != 1
            || _entries[0].Model is not { FilePath: null, IsDirty: false } model
            || !string.IsNullOrEmpty(model.Text))
        {
            return false;
        }

        Tabs.Items.Remove(_entries[0].Item);
        _entries.RemoveAt(0);
        return true;
    }
}