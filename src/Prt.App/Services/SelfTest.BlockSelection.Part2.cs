using System.Windows;
using Prt.App.Views;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**块选区与块级操作**（P2 块级完备；<see cref="SelfTest"/> 的 partial）。
/// <para>
/// 覆盖：选区的建立与清除（单击 / Ctrl 加减选 / Shift 连选 / Esc）、由选区驱动的删除（含子树）、
/// 块级剪贴板、层级升降，以及三条硬约束在选区上的落法——
/// ① 回读等价（删完/升降完的源码重新解析后结构仍成立）；
/// ② 拒绝可解释（空选区时给出可读原因，而不是"点了没反应"）；
/// ③ 一步一撤销（一次批量操作 = 一次撤销即逐字回原）。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    private static async Task<string> BlockSelectionDeleteSubtreeAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-1\" title=\"第一章\"\n章内第一段。\n\n章内第二段。\n::: end section\n\n尾部段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var section = document.Root.Children.OfType<SectionBlock>().FirstOrDefault()
                          ?? throw new InvalidOperationException("夹具缺少章节块");

            view.SelectBlockForTest(section);
            if (!view.DeleteSelectedBlocks())
            {
                throw new InvalidOperationException("删除章节块失败");
            }

            await view.ReparseAsync();

            if (view.Text.Contains("章内第一段", StringComparison.Ordinal)
                || view.Text.Contains("章内第二段", StringComparison.Ordinal)
                || view.Text.Contains("end section", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("章节子树没删干净：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (!view.Text.Contains("尾部段落", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("章节之后的段落被误删：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } after || after.HasErrors || after.Root.Children.OfType<SectionBlock>().Any())
            {
                throw new InvalidOperationException("删除后仍有章节块或无法干净回读");
            }

            return "章节块连同子树与结束围栏一并删除，后续段落完好且干净回读";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块级剪贴板：Ctrl+C 复制选中块 → Ctrl+V 粘贴到其后（经 SRT 同一收口）。</summary>
    private static async Task<string> BlockSelectionClipboardAsync()
    {
        var (view, window) = await CreateViewAsync(BlockSelectionFixture);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var (_, paragraphs, _, _) = SplitFixture(view);
            view.SelectBlockForTest(paragraphs[0]);

            // 剪贴板是**全局资源**，会被别的进程短暂占用（自检环境里也遇到过）：
            // 复制 / 粘贴各给它几次机会，彻底失败才判红——并说明是占用而不是逻辑错。
            if (!await RetryClipboardAsync(() => view.CopySelectedBlocks()))
            {
                throw new InvalidOperationException("复制选中块失败（剪贴板可能被其他进程占用）：" + (status ?? "（无提示）"));
            }

            if (status is null || !status.Contains("已复制", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("复制后状态栏未反馈：" + (status ?? "（无）"));
            }

            if (!await RetryClipboardAsync(() => view.PasteAfterSelectedBlocks()))
            {
                throw new InvalidOperationException("粘贴失败（剪贴板可能被其他进程占用）：" + (status ?? "（无提示）"));
            }

            await view.ReparseAsync();

            // 直接断言：源码里「第一段。」应出现两次（原块 + 粘贴进来的那一份）。
            var occurrences = CountOccurrences(view.Text, "第一段。");
            if (occurrences != 2)
            {
                throw new InvalidOperationException(
                    $"复制粘贴后『第一段。』应出现 2 次，实得 {occurrences}：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } after || after.HasErrors)
            {
                throw new InvalidOperationException("粘贴后源码无法干净回读");
            }

            return "复制选中块到剪贴板并粘贴到其后（源码中出现两份）且干净回读";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>层级升降：对多个选中块各加 / 去两个空格（列表条目因此成为嵌套子项），一次撤销回原。</summary>
    private static async Task<string> BlockSelectionIndentAsync()
    {
        var (view, window) = await CreateViewAsync(BlockSelectionFixture);
        try
        {
            var before = view.Text;
            var (_, _, _, items) = SplitFixture(view);

            view.SelectBlockForTest(items[0]);
            view.SelectBlockForTest(items[1], add: true);

            if (!view.TryIndentBlockSelection(deeper: true))
            {
                throw new InvalidOperationException("提高选中块层级失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("  - 甲", StringComparison.Ordinal)
                || !view.Text.Contains("  - 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("缩进没写回：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } after || after.HasErrors)
            {
                throw new InvalidOperationException("缩进后源码无法干净回读");
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            return "两个选中条目同时缩进两格，一次撤销逐字回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>空选区时的拒绝口径：必须给出可读原因（不允许"点了没反应"）。</summary>
    private static async Task<string> BlockSelectionEmptyRefusalAsync()
    {
        var (view, window) = await CreateViewAsync(BlockSelectionFixture);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            if (view.DeleteSelectedBlocks())
            {
                throw new InvalidOperationException("没有选区时不该删掉任何东西");
            }

            if (status is null || !status.Contains("选中", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时未给出可读原因：" + (status ?? "（无）"));
            }

            status = null;
            if (view.CopySelectedBlocks())
            {
                throw new InvalidOperationException("没有选区时不该复制任何东西");
            }

            if (status is null || !status.Contains("选中", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("复制被拒时未给出可读原因：" + (status ?? "（无）"));
            }

            if (!string.Equals(view.Text, BlockSelectionFixture, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被拒的操作改动了源码");
            }

            return "空选区时删除 / 复制都被拒绝并说明原因，源码未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>把块选区夹具拆成用例需要的几块（标题 / 两个段落 / 列表与条目）。</summary>
    private static (HeadingBlock Heading, List<ParagraphBlock> Paragraphs, ListBlock List, List<ListItemBlock> Items)
        SplitFixture(DocumentView view)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        var heading = document.Root.Children.OfType<HeadingBlock>().FirstOrDefault()
                      ?? throw new InvalidOperationException("夹具缺少标题块");
        var paragraphs = document.Root.Children.OfType<ParagraphBlock>().ToList();
        if (paragraphs.Count < 2)
        {
            throw new InvalidOperationException("夹具缺少两个段落");
        }

        var list = document.Root.Children.OfType<ListBlock>().FirstOrDefault()
                   ?? throw new InvalidOperationException("夹具缺少列表块");

        return (heading, paragraphs, list, list.Items);
    }

    /// <summary>统计文本里某个片段出现的次数（剪贴板往返用）。</summary>
    /// <remarks>
    /// 用 <c>Split</c> 而不是"循环里累加下标"：后者在静态检查里长得像"循环内字符串拼接"，
    /// 每次都要人工去解释一遍；这里既更短也更直白（出现 N 次就有 N+1 段）。
    /// </remarks>
    private static int CountOccurrences(string text, string fragment)
        => fragment.Length == 0 ? 0 : text.Split(fragment, StringSplitOptions.None).Length - 1;

    /// <summary>
    /// 剪贴板操作的重试包装（全局资源会被别的进程短暂占用）：
    /// 最多试三次、每次间隔 60ms，避免自检因为"剪贴板正好被别人占着"偶发红灯。
    /// </summary>
    private static async Task<bool> RetryClipboardAsync(Func<bool> action, int attempts = 3)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            if (action())
            {
                return true;
            }

            await Task.Delay(60);
        }

        return false;
    }
}
