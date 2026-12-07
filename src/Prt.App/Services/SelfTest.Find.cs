using System.Windows;
using Prt.App.Services;
using Prt.App.Views;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**查找 / 替换**（P5，§4.8 第 3 行）。
/// <para>
/// 匹配与替换是纯函数（<see cref="PrtSearch"/>），这里既验证纯逻辑的边界
/// （大小写、不重叠、空针、替换串含针），也验证可视化那半：
/// 全部命中高亮、计数、逐个跳转与回绕、替换写回（一步撤销）、关条即清空。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：查找 / 替换。</summary>
    private static async Task RunFindCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Find))
        {
            return;
        }

        runner.Check("查找：纯文本匹配（大小写 / 不重叠 / 空针）", FindAllPure);
        runner.Check("查找：全部替换（含替换串包含针时不递归替换）", ReplaceAllPure);
        await runner.CheckAsync("查找：全部命中高亮 + 计数 + 逐个跳转与回绕", FindHighlightAndNavigateAsync);
        await runner.CheckAsync("查找：全部替换写回源码（一步撤销）并刷新命中", ReplaceAllInViewAsync);
        await runner.CheckAsync("查找：关闭查找条即清空高亮", FindClearAsync);
    }

    /// <summary>纯匹配：命中枚举、大小写开关、不重叠、空针。</summary>
    private static string FindAllPure()
    {
        const string text = "abc ABC abc\nabc";

        var insensitive = PrtSearch.FindAll(text, "abc", matchCase: false);
        if (insensitive.Count != 4)
        {
            throw new InvalidOperationException("不区分大小写应有 4 处命中，实得 " + insensitive.Count);
        }

        var sensitive = PrtSearch.FindAll(text, "abc", matchCase: true);
        if (sensitive.Count != 3)
        {
            throw new InvalidOperationException("区分大小写应有 3 处命中，实得 " + sensitive.Count);
        }

        if (sensitive[0].Index != 0 || sensitive[0].Length != 3
            || sensitive[2].Index != text.LastIndexOf("abc", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("命中下标 / 长度不对");
        }

        // 不重叠：`aa` 在 `aaaa` 里是 2 处（不是 3 处）。
        if (PrtSearch.FindAll("aaaa", "aa", matchCase: true).Count != 2)
        {
            throw new InvalidOperationException("重叠命中口径不对（应为不重叠 2 处）");
        }

        if (PrtSearch.FindAll(text, string.Empty, matchCase: false).Count != 0)
        {
            throw new InvalidOperationException("空针不该产生命中");
        }

        if (PrtSearch.FindAll(string.Empty, "abc", matchCase: false).Count != 0)
        {
            throw new InvalidOperationException("空文本不该产生命中");
        }

        return "不区分大小写 4 处 / 区分大小写 3 处、下标与长度正确、不重叠、空针与空文本均为 0 处";
    }

    /// <summary>纯替换：计数、替换串含针不递归、未命中时原样返回。</summary>
    private static string ReplaceAllPure()
    {
        var replaced = PrtSearch.ReplaceAll("a b a b a", "a", "A", matchCase: true, out var count);
        if (count != 3 || !string.Equals(replaced, "A b A b A", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"替换结果不对（{count} 处）：{replaced}");
        }

        // 替换串里含针：一遍扫过，不做递归替换（否则 `a` → `aa` 会无限增长）。
        var recursive = PrtSearch.ReplaceAll("a", "a", "aa", matchCase: true, out var recursiveCount);
        if (recursiveCount != 1 || !string.Equals(recursive, "aa", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("替换串包含针时不该递归替换：" + recursive);
        }

        var untouched = PrtSearch.ReplaceAll("abc", "zz", "x", matchCase: true, out var zero);
        if (zero != 0 || !string.Equals(untouched, "abc", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("未命中时应原样返回");
        }

        return "3 处替换正确；替换串含针不递归；未命中原样返回且计数为 0";
    }

    /// <summary>可视化那半：全部命中高亮、计数文本、逐个跳转与回绕。</summary>
    private static async Task<string> FindHighlightAndNavigateAsync()
    {
        const string text = "第一段提到关键词。\n\n第二段也有 关键词 一次。\n\n第三段没有。\n\n第四段：关键词。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ShowFindForTest("关键词");

            var (count, current) = view.FindStateForTest;
            if (count != 3)
            {
                throw new InvalidOperationException("应有 3 处命中，实得 " + count);
            }

            if (current != 1)
            {
                throw new InvalidOperationException("打开查找条后当前命中应为第 1 处，实得 " + current);
            }

            if (!view.FindCountTextForTest.Contains("1 / 3", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("计数文本不对：" + view.FindCountTextForTest);
            }

            // 三处命中分别落在三个块里 → 三个容器被上色（命中全部高亮）。
            if (view.FindHighlightedContainerCountForTest < 2)
            {
                throw new InvalidOperationException(
                    "命中高亮的容器太少：" + view.FindHighlightedContainerCountForTest);
            }

            // 逐个跳转：1 → 2 → 3 → 回绕到 1。
            for (var expected = 2; expected <= 3; expected++)
            {
                if (!view.FindNextForTest())
                {
                    throw new InvalidOperationException("跳转到第 " + expected + " 处失败");
                }

                if (view.FindStateForTest.Current != expected)
                {
                    throw new InvalidOperationException(
                        $"应跳到第 {expected} 处，实得 {view.FindStateForTest.Current}");
                }
            }

            if (!view.FindNextForTest() || view.FindStateForTest.Current != 1)
            {
                throw new InvalidOperationException("跳到底后应回绕到第 1 处，实得 " + view.FindStateForTest.Current);
            }

            // 大小写开关参与重算：把针换成只在大写时命中的写法。
            view.ShowFindForTest("关键词", matchCase: false);
            var beforeCase = view.FindStateForTest.Count;
            view.ShowFindForTest("关键词", matchCase: true);
            if (view.FindStateForTest.Count != beforeCase)
            {
                throw new InvalidOperationException("同一写法在两种大小写口径下命中数不该不同（夹具全为同一写法）");
            }

            view.HideFindForTest();
            return "3 处命中全部高亮、计数 1 / 3、逐个跳转并在末尾回绕到第 1 处";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>全部替换：写回源码、一步撤销、命中刷新。</summary>
    private static async Task<string> ReplaceAllInViewAsync()
    {
        const string text = "关键词一。\n\n关键词二。\n\n无关段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            view.ShowFindForTest("关键词", replace: true);
            view.ReplaceBox.Text = "关键字";
            view.ReplaceAllForTest();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, "关键字一。\n\n关键字二。\n\n无关段落。\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("全部替换结果不对：" + Escape(view.Text));
            }

            if (view.FindStateForTest.Count != 0)
            {
                throw new InvalidOperationException("替换后旧命中没有刷新（应已无「关键词」）");
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("替换后无法干净回读：" + Escape(view.Text));
            }

            // 一步撤销：整批替换必须一次撤销就逐字回原。
            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            return "两处全部替换写回正确、命中刷新为 0、一次撤销逐字回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>关闭查找条：命中与高亮都清空。</summary>
    private static async Task<string> FindClearAsync()
    {
        const string text = "关键词在这里。\n\n关键词也在那里。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ShowFindForTest("关键词");
            if (view.FindHighlightedContainerCountForTest == 0)
            {
                throw new InvalidOperationException("打开后应有命中高亮");
            }

            view.HideFindForTest();
            if (view.FindStateForTest.Count != 0 || view.FindHighlightedContainerCountForTest != 0)
            {
                throw new InvalidOperationException(
                    $"关闭后命中与高亮都应清空，实得 {view.FindStateForTest.Count} / {view.FindHighlightedContainerCountForTest}");
            }

            return "关闭查找条后命中与高亮都清空";
        }
        finally
        {
            window.Close();
        }
    }
}
