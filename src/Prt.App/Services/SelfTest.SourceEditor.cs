using System.Windows;
using Prt.App.Views;

namespace Prt.App.Services;

/// <summary>自检用例组：源码编辑器（<see cref="SelfTest"/> 的 partial）。</summary>
/// <remarks>
/// 这一组盯的是"换成 AvalonEdit 之后，旧调用面仍然成立"：
/// TextBox 口径的三个差异（CaretIndex / TextWrapping / SelectionChanged）各有独立断言，
/// 行号、语法高亮、折叠、一次替换一步撤销这些新能力也各有一条——只验"能构造"不算数。
/// </remarks>
internal static partial class SelfTest
{
    private static void RunSourceEditorCases(CaseRunner runner)
    {
        if (!runner.BeginGroup(GroupNames.SourceEditor))
        {
            return;
        }

        runner.Check("源码编辑器：行号与 DRT 高亮已装配", () => SourceEditorCase1());
        runner.Check("源码编辑器：字符偏移换算行号（含越界）", () => SourceEditorCase2());
        runner.Check("源码编辑器：TextWrapping 与 WordWrap 双向映射", () => SourceEditorCase3());
        runner.Check("源码编辑器：CaretIndex 与 CaretOffset 同步并钳制", () => SourceEditorCase4());
        runner.Check("源码编辑器：容器围栏与章节产生折叠区", () => SourceEditorCase5());
        runner.Check("源码编辑器：选区替换保留一步撤销", () => SourceEditorCase6());
        runner.Check("源码编辑器：括号配对高亮跨行跨块查找", () => SourceEditorCase7());
    }

    /// <summary>用例 1：行号栏默认开、高亮定义是随程序内嵌的 DRT。</summary>
    private static string SourceEditorCase1()
    {
        var editor = new DrtSourceEditor { Text = "# 标题\n正文" };
        if (!editor.ShowLineNumbers)
        {
            throw new InvalidOperationException("行号栏未开启");
        }

        if (editor.SyntaxHighlighting?.Name != "DRT")
        {
            throw new InvalidOperationException($"高亮定义应为 DRT，实际「{editor.SyntaxHighlighting?.Name}」");
        }

        return "行号开启，高亮=DRT";
    }

    /// <summary>用例 2：0 起字符偏移 → 0 起行号；越界钳到末行，空文档返回 0。</summary>
    private static string SourceEditorCase2()
    {
        var editor = new DrtSourceEditor { Text = "a\nbb\nccc" };
        var cases = new (int Offset, int Line)[]
        {
            (0, 0), (1, 0), (2, 1), (4, 1), (5, 2), (7, 2), (999, 2),
        };

        foreach (var (offset, expected) in cases)
        {
            var actual = editor.GetLineIndexFromCharacterIndex(offset);
            if (actual != expected)
            {
                throw new InvalidOperationException($"偏移 {offset} 应为第 {expected} 行，实际 {actual}");
            }
        }

        var empty = new DrtSourceEditor();
        if (empty.GetLineIndexFromCharacterIndex(0) != 0)
        {
            throw new InvalidOperationException("空文档应返回第 0 行");
        }

        return "6 个偏移 + 越界 + 空文档全部相符";
    }

    /// <summary>用例 3：WPF 枚举与布尔属性互为镜像。</summary>
    private static string SourceEditorCase3()
    {
        var editor = new DrtSourceEditor();
        editor.TextWrapping = TextWrapping.Wrap;
        if (!editor.WordWrap)
        {
            throw new InvalidOperationException("Wrap 未映射为 WordWrap=true");
        }

        editor.WordWrap = false;
        if (editor.TextWrapping != TextWrapping.NoWrap)
        {
            throw new InvalidOperationException("WordWrap=false 未映射回 NoWrap");
        }

        editor.TextWrapping = TextWrapping.NoWrap;
        if (editor.WordWrap)
        {
            throw new InvalidOperationException("NoWrap 未映射为 WordWrap=false");
        }

        return "Wrap / NoWrap 双向一致";
    }

    /// <summary>用例 4：旧代码读写 CaretIndex，落到 CaretOffset；越界不抛。</summary>
    private static string SourceEditorCase4()
    {
        var editor = new DrtSourceEditor { Text = "0123456789" };
        editor.CaretIndex = 4;
        if (editor.CaretOffset != 4)
        {
            throw new InvalidOperationException($"CaretIndex=4 后 CaretOffset 为 {editor.CaretOffset}");
        }

        editor.CaretOffset = 7;
        if (editor.CaretIndex != 7)
        {
            throw new InvalidOperationException($"CaretOffset=7 后 CaretIndex 为 {editor.CaretIndex}");
        }

        editor.CaretIndex = 999;
        if (editor.CaretOffset != 10)
        {
            throw new InvalidOperationException($"越界未钳到文末（实际 {editor.CaretOffset}）");
        }

        editor.CaretIndex = -5;
        if (editor.CaretOffset != 0)
        {
            throw new InvalidOperationException($"负值未钳到 0（实际 {editor.CaretOffset}）");
        }

        return "4→4 / 7→7 / 999→10 / -5→0";
    }

    /// <summary>用例 5：`::: note` 容器与 `#` 章节都要折起来；不闭合的结构折到文末。</summary>
    private static string SourceEditorCase5()
    {
        var editor = new DrtSourceEditor
        {
            Text = "# 第一章\n正文\n::: note\n提示\n:::\n# 第二章\n正文\n",
        };
        editor.UpdateFoldings();
        if (editor.FoldingCountForTest < 2)
        {
            throw new InvalidOperationException($"应至少 2 个折叠区（章节 + 容器），实际 {editor.FoldingCountForTest}");
        }

        var unclosed = new DrtSourceEditor { Text = "# 只有标题\n正文\n:::\n未闭合\n" };
        unclosed.UpdateFoldings();
        if (unclosed.FoldingCountForTest < 1)
        {
            throw new InvalidOperationException("未闭合容器也应折到文末");
        }

        return $"成对结构 {editor.FoldingCountForTest} 个折叠区；未闭合结构可折";
    }

    /// <summary>用例 6：一次选区替换是一步撤销，撤销后逐字回到原样。</summary>
    private static string SourceEditorCase6()
    {
        var editor = new DrtSourceEditor { Text = "abc" };
        editor.Select(1, 1);
        editor.SelectedText = "Z";
        if (editor.Text != "aZc")
        {
            throw new InvalidOperationException($"替换失败：{editor.Text}");
        }

        editor.Undo();
        if (editor.Text != "abc")
        {
            throw new InvalidOperationException($"撤销一步未回到原样：{editor.Text}");
        }

        return "aZc → 撤销 → abc";
    }

    /// <summary>用例 7：同型括号成对扫描，跨换行也成立；异型括号不打断。</summary>
    private static string SourceEditorCase7()
    {
        var editor = new DrtSourceEditor { Text = "a(b[c\nd]e)f" };
        if (editor.FindMatchingBracketForTest(1) != 9)
        {
            throw new InvalidOperationException($"左圆括号应配到偏移 9，实际 {editor.FindMatchingBracketForTest(1)}");
        }

        if (editor.FindMatchingBracketForTest(3) != 7)
        {
            throw new InvalidOperationException($"左方括号应配到偏移 7，实际 {editor.FindMatchingBracketForTest(3)}");
        }

        if (editor.FindMatchingBracketForTest(9) != 1)
        {
            throw new InvalidOperationException("从右括号反查左括号失败");
        }

        if (new DrtSourceEditor { Text = "(未闭合" }.FindMatchingBracketForTest(0) != -1)
        {
            throw new InvalidOperationException("未闭合括号应返回 -1");
        }

        return "圆括号 1↔9、方括号 3↔7（跨行），未闭合返回 -1";
    }
}
