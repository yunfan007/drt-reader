using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.App.Models;
using Prt.App.Services;

namespace Prt.App.Views;

// 标签页右键菜单与鼠标中键关闭（MainWindow 的 partial）。
public partial class MainWindow
{
    /// <summary>为标签页装配右键菜单与中键关闭行为。</summary>
    private void AttachTabBehaviors(TabItem item, DocumentTab model)
    {
        item.ContextMenu = BuildTabContextMenu(model, item);
        item.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                CloseTab(model);
            }
        };
    }

    private ContextMenu BuildTabContextMenu(DocumentTab model, TabItem item)
    {
        var menu = new ContextMenu();
        var close = new MenuItem { Header = Localizer.T("tab.menu.close") };
        close.Click += (_, _) => CloseTab(model);

        var closeOthers = new MenuItem { Header = Localizer.T("tab.menu.closeothers") };
        closeOthers.Click += (_, _) => CloseOtherTabs(model);

        var closeAll = new MenuItem { Header = Localizer.T("tab.menu.closeall") };
        closeAll.Click += OnCloseAllClick;

        var copyPath = new MenuItem { Header = Localizer.T("tab.menu.copypath") };
        copyPath.Click += (_, _) => CopyTabPath(model);

        menu.Items.Add(close);
        menu.Items.Add(closeOthers);
        menu.Items.Add(closeAll);
        menu.Items.Add(new Separator());
        menu.Items.Add(copyPath);
        menu.Opened += (_, _) =>
        {
            if (Tabs.Items.Contains(item))
            {
                Tabs.SelectedItem = item;
            }

            closeOthers.IsEnabled = _entries.Count > 1;
            copyPath.IsEnabled = !string.IsNullOrEmpty(model.FilePath);
        };
        return menu;
    }

    /// <summary>关闭除 <paramref name="keep"/> 之外的标签；遇到用户拒绝放弃修改即停止，并保持目标标签选中。</summary>
    private void CloseOtherTabs(DocumentTab keep)
    {
        var keepEntry = _entries.FirstOrDefault(candidate => ReferenceEquals(candidate.Model, keep));
        if (keepEntry is null)
        {
            return;
        }

        Tabs.SelectedItem = keepEntry.Item;
        foreach (var entry in _entries.Where(candidate => !ReferenceEquals(candidate.Model, keep)).ToList())
        {
            CloseTab(entry.Model);
            if (!Tabs.Items.Contains(keepEntry.Item))
            {
                return;
            }

            if (Tabs.Items.Contains(entry.Item))
            {
                break;
            }

            Tabs.SelectedItem = keepEntry.Item;
        }

        Tabs.SelectedItem = keepEntry.Item;
    }

    private void CopyTabPath(DocumentTab model)
    {
        if (string.IsNullOrEmpty(model.FilePath))
        {
            return;
        }

        try
        {
            Clipboard.SetText(model.FilePath);
            SetStatus(Localizer.T("status.tab.copiedpath", model.FilePath));
        }
        catch (Exception ex) when (ex is COMException or ExternalException)
        {
            SetStatus(Localizer.T("status.tab.copypath.failed"));
        }
    }
}