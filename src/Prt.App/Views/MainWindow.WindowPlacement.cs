using System.Windows;
using Prt.App.Services;

namespace Prt.App.Views;

// 主窗口尺寸与最大化状态持久化（MainWindow 的 partial）。
public partial class MainWindow
{
    /// <summary>启动时恢复上次退出时的窗口尺寸与最大化状态（0 表示保持 XAML 默认）。</summary>
    private void ApplySavedWindowPlacement()
    {
        var settings = SettingsStore.Current;
        if (settings.WindowWidth > 0d)
        {
            Width = Math.Max(MinWidth, settings.WindowWidth);
        }

        if (settings.WindowHeight > 0d)
        {
            Height = Math.Max(MinHeight, settings.WindowHeight);
        }

        if (settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>退出前记录窗口尺寸与最大化状态；自检模式不写用户设置。</summary>
    private void RememberWindowPlacement()
    {
        if (App.IsSelfTest)
        {
            return;
        }

        var maximized = WindowState == WindowState.Maximized;
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;
        var width = bounds.Width > 0d && double.IsFinite(bounds.Width) ? bounds.Width : Width;
        var height = bounds.Height > 0d && double.IsFinite(bounds.Height) ? bounds.Height : Height;

        var settings = SettingsStore.Current.Clone();
        settings.WindowWidth = Math.Round(width);
        settings.WindowHeight = Math.Round(height);
        settings.WindowMaximized = maximized;
        settings.Normalize();

        var current = SettingsStore.Current;
        if (current.WindowWidth == settings.WindowWidth
            && current.WindowHeight == settings.WindowHeight
            && current.WindowMaximized == settings.WindowMaximized)
        {
            return;
        }

        SettingsStore.Update(settings);
        _ = SettingsStore.TrySave(out _);
    }
}