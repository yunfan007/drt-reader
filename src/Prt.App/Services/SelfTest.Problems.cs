using System.Windows;
using System.Windows.Input;
using Prt.App.Views;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>自检用例组：诊断面板（<see cref="SelfTest"/> 的 partial）。</summary>
internal static partial class SelfTest
{
    /// <summary>诊断面板：标准单行文本、排序、过滤、计数、上下条定位、界面接线。</summary>
    private static async Task RunProblemCasesAsync(CaseRunner runner)
    {
        if (!runner.BeginGroup(GroupNames.Problems))
        {
            return;
        }

        // 21.4.5 的单行写法是本组的硬判据：界面、复制、报告三处共用一份，差一个空格都算不合格。
        runner.Check("诊断单行文本符合 21.4.5", () => ProblemCase1());
        runner.Check("诊断行排序与过滤", () => ProblemCase2());
        runner.Check("诊断三类计数", () => ProblemCase3());
        runner.Check("诊断上下条回绕", () => ProblemCase4());
        runner.Check("诊断面板界面接线", () => ProblemCase5());
        runner.Check("诊断过滤档位随设置持久化", () => ProblemCase6());
        runner.Check("多标签诊断按文件汇总投影（D1-2）", () => ProblemCase7());
        await runner.CheckAsync("诊断面板跨标签分组与跳转（D1-2）", () => ProblemCase8());
    }

    /// <summary>用例 1：`文件:行:列: 严重度 代码: 消息`，文件缺省写作 `&lt;内存&gt;`。</summary>
    private static string ProblemCase1()
    {
        var error = new Diagnostic(DiagnosticSeverity.Error, "PRT0001", "未闭合的围栏", 3, 5);
        var item = new ProblemItem(error, "示例.drt");
        const string expected = "示例.drt:3:5: 错误 PRT0001: 未闭合的围栏";
        if (item.StandardText != expected)
        {
            throw new InvalidOperationException($"实测「{item.StandardText}」，应为「{expected}」");
        }

        var memory = new ProblemItem(new Diagnostic(DiagnosticSeverity.Info, "PRT0023", "旧写法", 1, 1), null);
        if (memory.StandardText != "<内存>:1:1: 提示 PRT0023: 旧写法")
        {
            throw new InvalidOperationException($"内存文档写法不符：「{memory.StandardText}」");
        }

        return "文件与内存两种写法均逐字相符";
    }

    /// <summary>用例 2：先按行、再按列稳定排序；过滤只留对应级别。</summary>
    private static string ProblemCase2()
    {
        var diagnostics = new[]
        {
            new Diagnostic(DiagnosticSeverity.Warning, "W_1", "警告甲", 5, 1),
            new Diagnostic(DiagnosticSeverity.Error, "E1", "错误甲", 1, 2),
            new Diagnostic(DiagnosticSeverity.Info, "I1", "提示甲", 9, 1),
            new Diagnostic(DiagnosticSeverity.Error, "E2", "错误乙", 1, 1),
        };

        var all = ProblemList.Build(diagnostics, "a.drt", ProblemFilter.All);
        if (all.Count != 4)
        {
            throw new InvalidOperationException($"全量应为 4 条，实测 {all.Count}");
        }

        var order = string.Join(",", all.Select(item => item.Code));
        if (order != "E2,E1,W_1,I1")
        {
            throw new InvalidOperationException($"排序应为 E2,E1,W_1,I1，实测 {order}");
        }

        var errors = ProblemList.Build(diagnostics, "a.drt", ProblemFilter.Error);
        if (errors.Count != 2 || errors.Any(item => item.Severity != DiagnosticSeverity.Error))
        {
            throw new InvalidOperationException($"错误过滤应为 2 条，实测 {errors.Count}");
        }

        if (ProblemList.Build(diagnostics, "a.drt", ProblemFilter.Warning).Count != 1
            || ProblemList.Build(diagnostics, "a.drt", ProblemFilter.Info).Count != 1)
        {
            throw new InvalidOperationException("警告 / 提示过滤条数不符");
        }

        return "4 条按行列排序，三档过滤各留其级";
    }

    /// <summary>用例 3：分类计数不受过滤影响。</summary>
    private static string ProblemCase3()
    {
        var diagnostics = new[]
        {
            new Diagnostic(DiagnosticSeverity.Error, "E1", "甲", 1, 1),
            new Diagnostic(DiagnosticSeverity.Error, "E2", "乙", 2, 1),
            new Diagnostic(DiagnosticSeverity.Warning, "W_1", "丙", 3, 1),
            new Diagnostic(DiagnosticSeverity.Info, "I1", "丁", 4, 1),
        };

        var (errors, warnings, infos) = ProblemList.Count(diagnostics);
        if (errors != 2 || warnings != 1 || infos != 1)
        {
            throw new InvalidOperationException($"实测 {errors}/{warnings}/{infos}，应为 2/1/1");
        }

        var empty = ProblemList.Count(null);
        if (empty != (0, 0, 0))
        {
            throw new InvalidOperationException("空诊断应计为 0/0/0");
        }

        return "错误 2 · 警告 1 · 提示 1，空集为 0";
    }

    /// <summary>用例 4：F8 / Shift+F8 的定位规则（含空列表与未选中）。</summary>
    private static string ProblemCase4()
    {
        var items = ProblemList.Build(
            new[]
            {
                new Diagnostic(DiagnosticSeverity.Error, "E1", "甲", 1, 1),
                new Diagnostic(DiagnosticSeverity.Error, "E2", "乙", 2, 1),
                new Diagnostic(DiagnosticSeverity.Error, "E3", "丙", 3, 1),
            },
            "a.drt",
            ProblemFilter.All);

        if (ProblemList.NextIndex(items, 2, 1) != 0
            || ProblemList.NextIndex(items, 0, -1) != 2
            || ProblemList.NextIndex(items, 1, 1) != 2
            || ProblemList.NextIndex(items, -1, 1) != 0
            || ProblemList.NextIndex(items, -1, -1) != 2
            || ProblemList.NextIndex(Array.Empty<ProblemItem>(), 0, 1) != -1)
        {
            throw new InvalidOperationException("回绕 / 端点 / 空列表有一项不符");
        }

        return "末条→首条、首条→末条、空列表返回 -1";
    }

    /// <summary>用例 5：面板控件齐全、过滤档位四项、空态默认隐藏、状态栏计数可点。</summary>
    private static string ProblemCase5()
    {
        var window = new MainWindow();
        try
        {
            if (window.ProblemsList is null || window.ProblemsEmptyText is null || window.ProblemCountText is null)
            {
                throw new InvalidOperationException("诊断面板缺少列表 / 空态 / 计数控件");
            }

            if (window.ProblemFilterBox.Items.Count != 4)
            {
                throw new InvalidOperationException($"过滤档位应为 4 项，实测 {window.ProblemFilterBox.Items.Count}");
            }

            // 没有打开文档时：列表让位给空态，而不是留一块空白。
            if (window.ProblemsEmptyText.Visibility != Visibility.Visible
                || window.ProblemsList.Visibility != Visibility.Collapsed)
            {
                throw new InvalidOperationException("无文档时应显示空态、隐藏列表");
            }

            if (window.StatusDiagnosticText.Cursor != Cursors.Hand)
            {
                throw new InvalidOperationException("状态栏诊断计数未做成可点");
            }
        }
        finally
        {
            window.Close();
        }

        return "列表 / 计数 / 四项过滤 / 空态 / 可点状态栏均就位";
    }

    /// <summary>用例 6：过滤档位保存到设置并回放，非法值回退到全部（D1-4）。</summary>
    private static string ProblemCase6()
    {
        var settings = new AppSettings { ProblemFilter = "bogus" };
        settings.Normalize();
        if (settings.ProblemFilter != "All")
        {
            throw new InvalidOperationException($"非法过滤档位应回退 All，实测 {settings.ProblemFilter}");
        }

        settings.ProblemFilter = "Warning";
        if (settings.Clone().ProblemFilter != "Warning")
        {
            throw new InvalidOperationException("Clone 未保留过滤档位");
        }

        var window = new MainWindow();
        try
        {
            window.ApplySettingsForTest(new AppSettings { ProblemFilter = "Warning" });
            if (window.ProblemFilterBox.SelectedIndex != 2
                || window.CaptureSettingsForTest().ProblemFilter != "Warning")
            {
                throw new InvalidOperationException(
                    $"过滤档位回放不符：索引={window.ProblemFilterBox.SelectedIndex}，捕获={window.CaptureSettingsForTest().ProblemFilter}");
            }
        }
        finally
        {
            window.Close();
        }

        return "非法值回退 All，Warning 可回放并保持下拉框同步";
    }

    /// <summary>用例 7：跨标签汇总保持逐文件投影，分组标题与标准单行文本互不污染。</summary>
    private static string ProblemCase7()
    {
        var sources = new (string FileLabel, string GroupLabel, IEnumerable<Diagnostic>? Diagnostics, object? Owner)[]
        {
            ("a.drt", "a.drt", new[] { new Diagnostic(DiagnosticSeverity.Error, "E1", "甲", 3, 2) }, "tabA"),
            ("<内存>", "草稿 1", new[]
            {
                new Diagnostic(DiagnosticSeverity.Warning, "W_1", "乙", 1, 1),
                new Diagnostic(DiagnosticSeverity.Info, "I1", "丙", 2, 1),
            }, "tabB"),
        };

        var all = ProblemList.BuildAcross(sources, ProblemFilter.All);
        if (all.Count != 3 || all.Count(item => ReferenceEquals(item.Owner, "tabA")) != 1
            || all.Count(item => ReferenceEquals(item.Owner, "tabB")) != 2)
        {
            throw new InvalidOperationException($"跨文件汇总应为 1+2=3 条，实测 {all.Count}");
        }

        var firstA = all.First(item => ReferenceEquals(item.Owner, "tabA"));
        if (firstA.GroupLabel != "a.drt" || firstA.StandardText != "a.drt:3:2: 错误 E1: 甲")
        {
            throw new InvalidOperationException($"文件条目标签不符：组={firstA.GroupLabel}，文本={firstA.StandardText}");
        }

        var firstB = all.First(item => ReferenceEquals(item.Owner, "tabB"));
        if (firstB.GroupLabel != "草稿 1" || firstB.FileLabel != "<内存>"
            || firstB.StandardText != "<内存>:1:1: 警告 W_1: 乙")
        {
            throw new InvalidOperationException($"内存条目标签不符：组={firstB.GroupLabel}，文本={firstB.StandardText}");
        }

        var errors = ProblemList.BuildAcross(sources, ProblemFilter.Error);
        if (errors.Count != 1 || !ReferenceEquals(errors[0].Owner, "tabA"))
        {
            throw new InvalidOperationException($"错误过滤应只留 tabA 的 1 条，实测 {errors.Count}");
        }

        return "两标签 3 条按来源投影，草稿分组标题独立，错误过滤只留错误项";
    }

    /// <summary>用例 8：多标签诊断在面板按文件分组；选中其它标签的条目会先切标签再定位。</summary>
    private static async Task<string> ProblemCase8()
    {
        var window = new MainWindow();
        try
        {
            const string badA = "::: run\nLOAD r0, 1\n<-- 未闭合甲\nEMIT @值, r0\n::: end run\n";
            const string badB = "::: run\nLOAD r0, 2\n<-- 未闭合乙\nEMIT @值, r0\n::: end run\n";
            var tabA = window.OpenTextTabForTest(badA);
            var tabB = window.OpenTextTabForTest(badB);
            await tabA.View.ReparseAsync();
            await tabB.View.ReparseAsync();
            window.RefreshProblemsForTest();

            var items = window.ProblemItemsForTest;
            var groupA = items.FirstOrDefault(item => ReferenceEquals(item.Owner, tabA));
            var groupB = items.FirstOrDefault(item => ReferenceEquals(item.Owner, tabB));
            if (groupA is null || groupB is null)
            {
                throw new InvalidOperationException("跨标签汇总缺少任一标签的诊断");
            }

            if (groupA.GroupLabel == groupB.GroupLabel)
            {
                throw new InvalidOperationException($"两个未命名标签的分组标题不应相同：{groupA.GroupLabel}");
            }

            if (window.ProblemsList.ItemsSource is not System.ComponentModel.ICollectionView view
                || view.Groups is null || view.Groups.Count < 2)
            {
                throw new InvalidOperationException("诊断列表未按文档分组成至少 2 组");
            }

            if (ReferenceEquals(window.ActiveEntryForTest, tabA))
            {
                throw new InvalidOperationException("前置条件不成立：后开的 tabB 应为活动标签");
            }

            window.ProblemsList.SelectedItem = groupA;
            if (!ReferenceEquals(window.ActiveEntryForTest, tabA))
            {
                throw new InvalidOperationException("选中其它标签的诊断后未切到对应标签");
            }

            if (window.ProblemsList.SelectedItem is not ProblemItem selected
                || !ReferenceEquals(selected.Owner, tabA) || selected.Line != groupA.Line)
            {
                throw new InvalidOperationException("切标签后未在重建列表里恢复选中同一条诊断");
            }
        }
        finally
        {
            window.Close();
        }

        return "两未命名标签各成一组，选中 tabA 条目自动切标签并保持选中";
    }
}
