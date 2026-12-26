using System.Windows;
using System.Windows.Controls;
using Prt.App.Services;
using Prt.App.Views;

namespace Prt.App.Services;

// 标签页右键菜单自检（MainWindow 的 partial 功能）。
internal static partial class SelfTest
{
    private static async Task<string> TabMenuCaseAsync()
    {
        var window = new MainWindow();
        await window.CompleteStartupForTestAsync();
        _ = window.ActiveEntryForTest ?? throw new InvalidOperationException("主窗口启动后没有活动标签");

        var second = window.OpenTextTabForTest("# 第二篇\n\n正文");
        var third = window.OpenTextTabForTest("# 第三篇\n\n正文");
        if (window.Tabs.Items.Count != 3)
        {
            throw new InvalidOperationException($"应打开 3 个标签，实际 {window.Tabs.Items.Count}");
        }

        // 保存对话框默认文件名：未命名按标签序号命名，已落盘沿用原文件名。
        var untitledName = MainWindow.DefaultSaveFileName(new Prt.App.Models.DocumentTab { UntitledIndex = 3 });
        var namedFile = MainWindow.DefaultSaveFileName(new Prt.App.Models.DocumentTab { FilePath = @"C:\docs\报告.prt" });
        if (untitledName != "未命名-3.prt" || namedFile != "报告.prt")
        {
            throw new InvalidOperationException($"保存默认文件名异常：{untitledName} / {namedFile}");
        }

        var menu = MainWindow.TabContextMenuForTest(second)
            ?? throw new InvalidOperationException("标签页缺少右键菜单");
        if (menu.Items.Count != 5 || menu.Items[3] is not Separator)
        {
            throw new InvalidOperationException($"标签页右键菜单项数或分隔符异常：{menu.Items.Count} 项");
        }

        AssertMenuItem(menu, 0, "tab.menu.close");
        AssertMenuItem(menu, 1, "tab.menu.closeothers");
        AssertMenuItem(menu, 2, "tab.menu.closeall");
        AssertMenuItem(menu, 4, "tab.menu.copypath");

        // 循环切换：正数向后、负数向前，首尾回绕。
        window.Tabs.SelectedIndex = 0;
        window.SwitchTabForTest(1);
        if (window.Tabs.SelectedIndex != 1)
        {
            throw new InvalidOperationException($"下一个标签应为 1，实际 {window.Tabs.SelectedIndex}");
        }

        window.SwitchTabForTest(-2);
        if (window.Tabs.SelectedIndex != 2)
        {
            throw new InvalidOperationException($"向前跨两个标签应回绕到 2，实际 {window.Tabs.SelectedIndex}");
        }

        window.SwitchTabForTest(1);
        if (window.Tabs.SelectedIndex != 0)
        {
            throw new InvalidOperationException($"末尾下一个标签应回绕到 0，实际 {window.Tabs.SelectedIndex}");
        }

        window.SwitchTabForTest(-1);
        if (window.Tabs.SelectedIndex != 2)
        {
            throw new InvalidOperationException($"首个上一个标签应回绕到 2，实际 {window.Tabs.SelectedIndex}");
        }

        // 全部保存：没有未保存修改时只给出提示，不弹保存对话框、不改标签。
        await window.SaveAllForTestAsync();
        var saveAllNone = Localizer.T("status.saveall.none");
        if (!string.Equals(window.StatusMessageForTest, saveAllNone, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"无脏文档时全部保存状态文案异常：{window.StatusMessageForTest}");
        }

        // 关闭未保存标签：取消保留标签；不保存则直接关闭（测试覆盖非保存分支，避免落盘弹窗）。
        third.Model.IsDirty = true;
        window.ConfirmCloseOverrideForTest = _ => MessageBoxResult.Cancel;
        window.CloseTabForTest(third.Model);
        if (window.Tabs.Items.Count != 3)
        {
            throw new InvalidOperationException($"取消关闭后标签不应减少，实际 {window.Tabs.Items.Count}");
        }

        window.ConfirmCloseOverrideForTest = _ => MessageBoxResult.No;
        window.CloseTabForTest(third.Model);
        if (window.Tabs.Items.Count != 2 || window.Tabs.Items.Contains(third.Item))
        {
            throw new InvalidOperationException($"选择不保存后标签应关闭，实际标签数 {window.Tabs.Items.Count}");
        }

        window.ConfirmCloseOverrideForTest = null;
        window.CloseOtherTabsForTest(second.Model);
        if (window.Tabs.Items.Count != 1 || !ReferenceEquals(window.ActiveEntryForTest, second))
        {
            throw new InvalidOperationException(
                $"关闭其他标签后应只剩并选中目标标签，实际标签数 {window.Tabs.Items.Count}");
        }

        window.CloseAllTabsForTest();
        if (window.Tabs.Items.Count != 1 || ReferenceEquals(window.ActiveEntryForTest, second))
        {
            throw new InvalidOperationException(
                $"关闭全部标签后应保留一个空白新标签，实际标签数 {window.Tabs.Items.Count}");
        }

        await ReopenClosedCaseAsync();

        _ = third;
        return "标签右键菜单 4 个操作齐全；关闭其他保留并选中目标标签，关闭全部后落回空白标签；重新打开恢复未命名正文与脏标记、替换空白占位并逆序出栈；循环切换正反向均回绕；无脏文档时全部保存给提示；未保存关闭取消保留、不保存关闭";
    }

    /// <summary>独立窗口验证重新打开关闭的标签：空栈提示、未命名正文/脏标记恢复、空白占位替换与逆序恢复。</summary>
    private static async Task ReopenClosedCaseAsync()
    {
        var window = new MainWindow();
        await window.CompleteStartupForTestAsync();

        await window.ReopenClosedTabForTestAsync();
        if (!string.Equals(window.StatusMessageForTest, Localizer.T("status.reopen.none"), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"空关闭栈重新打开提示异常：{window.StatusMessageForTest}");
        }

        var extra = window.OpenTextTabForTest("# 关闭后重开\n\n正文");
        extra.View.MarkDirty();
        window.ConfirmCloseOverrideForTest = _ => MessageBoxResult.No;
        window.CloseTabForTest(extra.Model);
        if (window.Tabs.Items.Count != 1)
        {
            throw new InvalidOperationException($"关闭额外标签后应只剩 1 个标签，实际 {window.Tabs.Items.Count}");
        }

        await window.ReopenClosedTabForTestAsync();
        var restored = window.ActiveEntryForTest
            ?? throw new InvalidOperationException("重新打开后没有活动标签");
        if (restored.Model.Text != "# 关闭后重开\n\n正文" || !restored.Model.IsDirty || window.Tabs.Items.Count > 2)
        {
            throw new InvalidOperationException(
                $"重新打开未命名标签异常：标签数 {window.Tabs.Items.Count}，脏={restored.Model.IsDirty}");
        }

        restored.View.MarkClean();
        window.ConfirmCloseOverrideForTest = null;
        window.CloseAllTabsForTest();
        if (window.Tabs.Items.Count != 1)
        {
            throw new InvalidOperationException($"关闭全部后应落回 1 个空白标签，实际 {window.Tabs.Items.Count}");
        }

        await window.ReopenClosedTabForTestAsync();
        if (window.Tabs.Items.Count != 1
            || window.ActiveEntryForTest?.Model.Text != "# 关闭后重开\n\n正文"
            || window.ActiveEntryForTest?.Model.IsDirty == true)
        {
            throw new InvalidOperationException(
                $"关闭全部后重新打开应替换空白占位并保持干净状态：标签数 {window.Tabs.Items.Count}");
        }
    }

    private static void AssertMenuItem(ContextMenu menu, int index, string key)
    {
        var expected = Localizer.T(key);
        if (menu.Items[index] is not MenuItem item
            || !string.Equals(item.Header as string, expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"标签右键菜单第 {index + 1} 项应为「{expected}」");
        }
    }
}