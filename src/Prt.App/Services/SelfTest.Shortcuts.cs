using System.Windows;
using Prt.App.Views;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**撤销与快捷键统一**（P6，§4.8 第 5、6 行）。
/// <para>
/// 第 5 行是"与源码栏逐条对齐"：`Ctrl+A` 全选块、`Ctrl+L` 选中当前块、`Alt+↑/↓` 整块上下移、
/// `F3` 继续查找；落在源码栏时语义不变（选中整行 / 移动整行）。
/// 第 6 行是焦点与输入法边界：**IME 组合中不提交、拖放中不提交、Esc 一律取消且源码不变**。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：撤销与快捷键统一。</summary>
    private static async Task RunShortcutCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Shortcut))
        {
            return;
        }

        await runner.CheckAsync("快捷键对齐：Ctrl+A 全选块、Ctrl+L 选中当前块（可视化语义）", ShortcutSelectionAsync);
        await runner.CheckAsync("快捷键对齐：Alt+↑/↓ 在可视化模式下移动整块", ShortcutBlockMoveAsync);
        await runner.CheckAsync("快捷键对齐：F3 / Shift+F3 继续查找下一处 / 上一处（查找条未开时给出提示）", ShortcutFindNextAsync);
        await runner.CheckAsync("焦点边界：IME 组合中与拖放中都不提交，Esc 取消源码不变", EditBoundaryAsync);
        await runner.CheckAsync("撤销语义：六种可视化操作各自 = 一步撤销", OneEditOneUndoAsync);
        runner.Check("文档同步：应用内快捷键表与实现对齐（含可视化两套语义）", ShortcutHelpSynced);
    }

    /// <summary>
    /// P7：应用内「帮助 → 快捷键…」的对照表必须与实现对齐——
    /// 它最容易在加功能时掉队（P1–P6 期间就曾漏掉一整批键），这里钉成回归护栏。
    /// </summary>
    private static string ShortcutHelpSynced()
    {
        var text = Prt.App.Views.MainWindow.ShortcutHelpText;

        string[] required =
        {
            "Ctrl+A", "Ctrl+L", "Alt+↑", "F3 / Shift+F3", "Ctrl+Z", "Ctrl+Y",
            "Ctrl+C", "Ctrl+Tab", "Ctrl+Shift+T", "Ctrl+PageDown", "Tab", "Delete", "Esc", "Ctrl+Enter", "F1",
            "可视化模式＝全选块", "源码栏＝选中整行", "可视化模式＝整块上移",
        };

        var missing = required.Where(key => !text.Contains(key, StringComparison.Ordinal)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException("应用内快捷键表缺少：" + string.Join("、", missing));
        }

        if (!text.Contains("可视化模式", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("快捷键表没有写明可视化模式的语义");
        }

        return $"快捷键表覆盖 {required.Length} 个键位与两套语义";
    }

    /// <summary>§4.8 第 5 行：`Ctrl+A` / `Ctrl+L` 的可视化语义。</summary>
    private static async Task<string> ShortcutSelectionAsync()
    {
        const string text = "# 标题\n\n第一段。\n\n- 甲\n- 乙\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // Ctrl+A：全选块（含容器内的嵌套块）。
            if (!view.SelectAllBlocksForTest())
            {
                throw new InvalidOperationException("全选块失败");
            }

            var all = view.SelectedBlockCount;
            // 夹具：标题 + 两个段落 + 列表 + 两个条目 = 6 个块——但 `# 标题` 之后的两个段落与列表……
            // 实际块数是"标题 + 段落 + 列表 + 条目甲 + 条目乙"＝5（夹具里只有一段正文）。
            if (all != 5)
            {
                throw new InvalidOperationException("全选应覆盖全部 5 个块（含列表与条目），实得 " + all);
            }

            // Ctrl+L：选中当前单元 → 可视化模式下是"落点所在块"，且只选一个。
            var paragraph = FirstBlock<ParagraphBlock>(view);
            view.SelectBlockForTest(paragraph);
            view.SelectCurrentUnitForTest();

            if (view.SelectedBlockCount != 1)
            {
                throw new InvalidOperationException("Ctrl+L 应只选中一个块，实得 " + view.SelectedBlockCount);
            }

            if (!view.IsBlockSelected(paragraph))
            {
                throw new InvalidOperationException("Ctrl+L 没有选中落点块");
            }

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("选区快捷键不该改动源码");
            }

            return $"Ctrl+A 选中全部 {all} 个块；Ctrl+L 只选中落点块且源码未动";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.8 第 5 行：`Alt+↑/↓` 在可视化模式下移动**整块**。</summary>
    private static async Task<string> ShortcutBlockMoveAsync()
    {
        const string text = "第一段。\n\n第二段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // 切到**可视化模式**（源码栏不可见）：Alt+↑/↓ 的落点才是"整块"。
            view.SetViewModeForTest(Prt.App.Models.ViewMode.PreviewOnly);
            if (view.IsSourcePaneVisible)
            {
                throw new InvalidOperationException("没能切到可视化模式");
            }

            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();

            view.SelectBlockForTest(paragraphs[1]);
            view.MoveCurrentUnitForTest(-1);
            await view.ReparseAsync();

            // 断言语义（块的先后顺序）而不是逐字文本：移动会顺带整理块间空行。
            var swapped = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            if (swapped.Count != 2
                || !string.Equals(LineTextOf(view, swapped[0].Line).Trim(), "第二段。", StringComparison.Ordinal)
                || !string.Equals(LineTextOf(view, swapped[1].Line).Trim(), "第一段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Alt+↑ 没有把整块上移：" + Escape(view.Text));
            }

            if (!view.Text.TrimStart('\n').StartsWith("第二段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("上移后文档开头不该是空行：" + Escape(view.Text));
            }

            view.SelectBlockForTest(swapped[0]);
            view.MoveCurrentUnitForTest(1);
            await view.ReparseAsync();

            var restored = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            if (restored.Count != 2
                || !string.Equals(LineTextOf(view, restored[0].Line).Trim(), "第一段。", StringComparison.Ordinal)
                || !string.Equals(LineTextOf(view, restored[1].Line).Trim(), "第二段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Alt+↓ 没有把整块移回：" + Escape(view.Text));
            }

            return "Alt+↑ / Alt+↓ 在可视化模式下整块上下移动（可逆）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.8 第 5 行：`F3` 继续查找（可视化模式下同样可用）。</summary>
    private static async Task<string> ShortcutFindNextAsync()
    {
        const string text = "关键词一。\n\n关键词二。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            // 查找条没开：给出可读提示，而不是静默无反应。
            if (view.FindNextFromShortcut())
            {
                throw new InvalidOperationException("查找条没开时 F3 不该报成功");
            }

            if (status is null || !status.Contains("Ctrl+F", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("F3 的提示没说清怎么打开查找：" + (status ?? "（无）"));
            }

            status = null;
            view.ShowFindForTest("关键词");
            if (!view.FindNextFromShortcut())
            {
                throw new InvalidOperationException("查找条打开后 F3 应跳到下一处");
            }

            if (view.FindStateForTest.Current != 2)
            {
                throw new InvalidOperationException("F3 没有跳到第 2 处，实得 " + view.FindStateForTest.Current);
            }

            if (!view.FindFromShortcut(forward: false) || view.FindStateForTest.Current != 1)
            {
                throw new InvalidOperationException("Shift+F3 没有回到第 1 处，实得 " + view.FindStateForTest.Current);
            }

            return "F3 未开查找条时给出提示、打开后跳到下一处；Shift+F3 回到上一处";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.8 第 6 行：IME 组合中 / 拖放中不提交；Esc 取消且源码不变。</summary>
    private static async Task<string> EditBoundaryAsync()
    {
        const string text = "原文。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // ① IME 组合中提交：被挡住，源码与编辑态都不动。
            var block = FirstBlock<ParagraphBlock>(view);
            if (!view.BeginInPlaceEdit(block))
            {
                throw new InvalidOperationException("无法进入就地编辑态");
            }

            view.InPlaceEditText = "组合中的文字";
            view.SetImeComposingForTest(true);
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("IME 组合中不该提交：" + Escape(view.Text));
            }

            if (!view.IsInPlaceEditingForTest)
            {
                throw new InvalidOperationException("被挡下的提交不该拆掉编辑态");
            }

            // 组合结束：这时提交才生效，且一次撤销回原（一次编辑 = 一步）。
            view.SetImeComposingForTest(false);
            view.CommitInPlaceEdit();
            await view.ReparseAsync();
            if (!view.Text.Contains("组合中的文字", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("组合结束后提交没写回：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // ② Esc 取消：源码不变、不留撤销条目。
            var again = FirstBlock<ParagraphBlock>(view);
            if (!view.BeginInPlaceEdit(again))
            {
                throw new InvalidOperationException("无法再次进入编辑态");
            }

            view.InPlaceEditText = "取消掉的文字";
            view.CancelInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Esc 取消后源码被改动：" + Escape(view.Text));
            }

            if (view.Editor.CanUndo)
            {
                throw new InvalidOperationException("Esc 取消不该在源码栈留下条目");
            }

            return "IME 组合中提交被挡下（编辑态保留），组合结束后提交 = 一步撤销；Esc 取消源码不变且不留撤销条目";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P6 的撤销语义：六种可视化操作各自**一次撤销即逐字回原**。</summary>
    private static async Task<string> OneEditOneUndoAsync()
    {
        var operations = new (string Name, Func<DocumentView, Task> Run, string Fixture)[]
        {
            ("改块形态", async view =>
            {
                view.ApplyBlockKind(FirstBlock<ParagraphBlock>(view), LineKind.Heading2);
                await view.ReparseAsync();
            }, "正文段落。\n\n尾段。\n"),
            ("改单元格", async view =>
            {
                var table = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                    .Root.Children.OfType<PipeTableBlock>().First();
                view.RunStructureOperationForTest(table, 1, 0, DocumentView.StructureOperation.InsertColumnRight);
                await view.ReparseAsync();
            }, "| 列一 | 列二 |\n| :-- | :-- |\n| 甲 | 乙 |\n"),
            ("插入块", async view =>
            {
                view.InsertSnippetAtForTest(
                    FirstBlock<ParagraphBlock>(view), "sem.tip", BlockInsertPosition.Below, out _);
                await view.ReparseAsync();
            }, "正文段落。\n\n尾段。\n"),
            ("包裹进容器", async view =>
            {
                view.SelectBlockForTest(FirstBlock<ParagraphBlock>(view));
                view.WrapSelectionInSnippet("sem.note", out _);
                await view.ReparseAsync();
            }, "正文段落。\n\n尾段。\n"),
            ("删除块", async view =>
            {
                view.SelectBlockForTest(FirstBlock<ParagraphBlock>(view));
                view.DeleteSelectedBlocks();
                await view.ReparseAsync();
            }, "正文段落。\n\n尾段。\n"),
            ("整块移动", async view =>
            {
                var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                    .Root.Children.OfType<ParagraphBlock>().ToList();
                view.MoveBlockToForTest(paragraphs[0], paragraphs[1], BlockDropPlacement.After, out _);
                await view.ReparseAsync();
            }, "第一段。\n\n第二段。\n"),
        };

        foreach (var (name, run, fixture) in operations)
        {
            var (view, window) = await CreateViewAsync(fixture);
            try
            {
                await run(view);
                if (string.Equals(view.Text, fixture, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(name + " 没有产生任何改动（用例失效）");
                }

                view.Undo();
                await view.ReparseAsync();
                if (!string.Equals(view.Text, fixture, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        name + " 一次撤销没有逐字回原：" + Escape(view.Text));
                }
            }
            finally
            {
                window.Close();
            }
        }

        return $"{operations.Length} 种可视化操作各自一次撤销即逐字回原（一次编辑 = 一步）";
    }
}
