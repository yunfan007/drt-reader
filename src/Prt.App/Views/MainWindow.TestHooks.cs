using System.Windows;
using Prt.App.Models;
using Prt.App.Services;
using Prt.Core.Import;
using StructLayoutKind = System.Runtime.InteropServices.LayoutKind;

namespace Prt.App.Views;

// 自检入口（MainWindow 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class MainWindow : Window
{
    // ─────────────────────────────── 自检入口（仅 SelfTest 使用）───────────────────────────────

    /// <summary>触发「打开示例文档」流程；SelfTest 调用以验证标签创建链路。</summary>
    internal Task OpenSampleForTestAsync() => OpenSampleAsync();

    /// <summary>通过与标签头 X 按钮完全相同的路径关闭标签。</summary>
    internal void CloseTabForTest(DocumentTab model) => CloseTab(model);

    /// <summary>按磁盘路径查找标签；返回 <c>null</c> 表示未找到。</summary>
    internal TabEntry? FindTabByPathForTest(string fullPath)
    {
        return _entries.FirstOrDefault(entry =>
            string.Equals(entry.Model.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>新开一个内存标签页并填入文本，返回其标签记录（自检用于多标签诊断分组）。</summary>
    internal TabEntry OpenTextTabForTest(string text)
    {
        _untitledCounter++;
        var model = new DocumentTab
        {
            Text = text,
            UntitledIndex = _untitledCounter,
        };
        return AddTab(model);
    }

    internal IReadOnlyList<ProblemItem> ProblemItemsForTest => _problemItems;

    internal void RefreshProblemsForTest() => UpdateProblems();

    internal TabEntry? ActiveEntryForTest => ActiveEntry;

    /// <summary>经与菜单相同的转换/建标签路径导入一段 HTML（自检用，不弹文件对话框）。</summary>
    internal TabEntry ImportHtmlForTest(string html) => AddImportedHtmlTab(HtmlImporter.Convert(html));
}
