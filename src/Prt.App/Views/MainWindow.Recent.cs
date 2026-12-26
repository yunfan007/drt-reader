using System.IO;
using System.Windows;
using System.Windows.Controls;
using Prt.App.Services;

namespace Prt.App.Views;

// 「文件 → 最近打开」菜单与最近列表持久化（MainWindow 的 partial）。
public partial class MainWindow : Window
{
    /// <summary>按设置里的最近列表重建子菜单：最多 8 项，底部提供清除命令。</summary>
    private void RefreshRecentFilesMenu(IReadOnlyList<string>? recent = null)
    {
        var items = recent ?? SettingsStore.Current.RecentFiles;
        RecentFilesMenu.Items.Clear();
        if (items.Count == 0)
        {
            RecentFilesMenu.Items.Add(new MenuItem
            {
                Header = Localizer.T("menu.file.recent.empty"),
                IsEnabled = false,
            });
            return;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var path = items[i];
            var item = new MenuItem
            {
                Header = $"{i + 1}. {Path.GetFileName(path)}",
                ToolTip = path,
                Tag = path,
            };
            item.Click += OnRecentFileClick;
            RecentFilesMenu.Items.Add(item);
        }

        RecentFilesMenu.Items.Add(new Separator());
        var clear = new MenuItem { Header = Localizer.T("menu.file.recent.clear") };
        clear.Click += OnClearRecentFilesClick;
        RecentFilesMenu.Items.Add(clear);
    }

    /// <summary>按开关决定是否记入最近列表（会话恢复等路径不重排历史）。</summary>
    private void RememberRecentIfEnabled(string path, bool enabled)
    {
        if (enabled)
        {
            RememberRecentFile(path);
        }
    }

    /// <summary>把成功打开 / 保存的文档移到最近列表首位并落盘。</summary>
    private void RememberRecentFile(string path)
    {
        if (App.IsSelfTest)
        {
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(path);
            var settings = SettingsStore.Current.Clone();
            settings.RememberRecentFile(fullPath);
            SettingsStore.Update(settings);
            _ = SettingsStore.TrySave(out _);
            RefreshRecentFilesMenu();
        }
        catch (Exception)
        {
            // 路径形态异常不应打断打开 / 保存流程；最近列表只是便利功能，失败时保持原列表。
        }
    }

    private void OnRecentFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && path.Length > 0)
        {
            RunGuarded(nameof(OnRecentFileClick), () => OpenPathAsync(path));
        }
    }

    private void OnClearRecentFilesClick(object sender, RoutedEventArgs e)
    {
        var settings = SettingsStore.Current.Clone();
        settings.RecentFiles.Clear();
        SettingsStore.Update(settings);
        _ = SettingsStore.TrySave(out _);
        RefreshRecentFilesMenu();
        SetStatus(Localizer.T("status.recent.cleared"));
    }
}