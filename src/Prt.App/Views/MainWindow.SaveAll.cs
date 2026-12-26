using System.Windows;
using Prt.App.Services;

namespace Prt.App.Views;

// 文件 → 全部保存（MainWindow 的 partial）。
public partial class MainWindow
{
    private void OnSaveAllClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(SaveAllAsync), () => SaveAllAsync());

    private async Task SaveAllAsync()
    {
        var dirty = _entries.Where(entry => entry.Model.IsDirty).ToList();
        if (dirty.Count == 0)
        {
            SetStatus(Localizer.T("status.saveall.none"));
            return;
        }

        var saved = await SaveAllDirtyAsync(dirty);
        SetStatus(saved
            ? Localizer.T("status.saveall.done", dirty.Count)
            : Localizer.T("status.saveall.aborted"));
    }
}