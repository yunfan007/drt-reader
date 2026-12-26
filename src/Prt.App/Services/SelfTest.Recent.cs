using System.IO;
using System.Windows.Controls;
using Prt.App.Views;

namespace Prt.App.Services;

// 「文件 → 最近打开」自检：模型去重/上限/Normalize 与菜单空态/条项重建。
internal static partial class SelfTest
{
    private static string RecentFileCase()
    {
        var settings = BuildRecentSettings();
        VerifyRecentModel(settings);
        VerifyRecentMenu();
        return "最近列表去重、上限 8 条、Normalize/Clone 独立，空态与条项菜单均正确";
    }

    private static AppSettings BuildRecentSettings()
    {
        var settings = new AppSettings();
        for (var i = 1; i <= 10; i++)
        {
            settings.RememberRecentFile(Path.Combine("recent", $"doc{i}.prt"));
        }

        if (settings.RecentFiles.Count != AppSettings.MaxRecentFiles)
        {
            throw new InvalidOperationException($"最近列表上限未生效：{settings.RecentFiles.Count} 条");
        }

        if (!settings.RecentFiles[0].EndsWith("doc10.prt", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("最新打开的文件未排在首位");
        }

        return settings;
    }

    private static void VerifyRecentModel(AppSettings settings)
    {
        var renamed = Path.Combine("recent", "DOC5.PRT");
        settings.RememberRecentFile(renamed);
        settings.RememberRecentFile("   ");
        if (settings.RecentFiles[0] != renamed || settings.RecentFiles.Count != AppSettings.MaxRecentFiles)
        {
            throw new InvalidOperationException("重复路径未按不区分大小写去重并移到首位");
        }

        var hits = settings.RecentFiles.Count(p => string.Equals(p, renamed, StringComparison.OrdinalIgnoreCase));
        if (hits != 1)
        {
            throw new InvalidOperationException($"重复路径出现 {hits} 次");
        }

        var normalized = new AppSettings
        {
            RecentFiles = [" a ", "", "A", "b", "c", "d", "e", "f", "g", "h", "i"],
        };
        normalized.Normalize();
        if (normalized.RecentFiles.Count != AppSettings.MaxRecentFiles
            || normalized.RecentFiles[0] != "a"
            || normalized.RecentFiles[1] != "b")
        {
            throw new InvalidOperationException("Normalize 未完成去空、去重或截断");
        }

        var clone = normalized.Clone();
        clone.RecentFiles.Clear();
        if (normalized.RecentFiles.Count != AppSettings.MaxRecentFiles)
        {
            throw new InvalidOperationException("Clone 的 RecentFiles 与原件共享了列表");
        }

        var directory = new AppSettings { LastDirectory = "  C:\\docs  " };
        directory.Normalize();
        var directoryClone = directory.Clone();
        directoryClone.LastDirectory = "D:\\other";
        if (directory.LastDirectory != @"C:\docs")
        {
            throw new InvalidOperationException($"目录记忆归一化或 Clone 异常：{directory.LastDirectory}");
        }
    }

    private static void VerifyRecentMenu()
    {
        var empty = new MainWindow();
        try
        {
            empty.ApplySettingsForTest(new AppSettings());
            var emptyItems = empty.RecentFilesMenu.Items.Cast<object>().ToArray();
            if (emptyItems.Length != 1 || emptyItems[0] is not MenuItem { IsEnabled: false })
            {
                throw new InvalidOperationException("空最近列表未显示单条禁用的占位项");
            }
        }
        finally
        {
            empty.Close();
        }

        var window = new MainWindow();
        try
        {
            var settings = new AppSettings();
            for (var i = 1; i <= 3; i++)
            {
                settings.RememberRecentFile(Path.Combine("recent", $"ui{i}.prt"));
            }

            window.ApplySettingsForTest(settings);
            var items = window.RecentFilesMenu.Items.Cast<object>().ToArray();
            if (items.Length != 5 || items[3] is not Separator || items[4] is not MenuItem)
            {
                throw new InvalidOperationException($"菜单项数不符：{items.Length} 项（应为 3 条 + 分隔符 + 清除）");
            }

            for (var i = 0; i < 3; i++)
            {
                var expected = settings.RecentFiles[i];
                var expectedHeader = $"{i + 1}. {Path.GetFileName(expected)}";
                var item = items[i] as MenuItem;
                var headerOk = string.Equals(item?.Header as string, expectedHeader, StringComparison.Ordinal);
                var tagOk = string.Equals(item?.Tag as string, expected, StringComparison.Ordinal);
                if (item is null || !headerOk || !tagOk)
                {
                    throw new InvalidOperationException(
                        $"第 {i + 1} 条最近项标题或路径不符：Header={item?.Header as string} Tag={item?.Tag as string} 期望={expected}");
                }
            }
        }
        finally
        {
            window.Close();
        }
    }
}