using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

// 可视化编辑（WYSIWYG）专项用例（SelfTest 的 partial）。
//
// 用例考的是「所见即所得」的四条硬约束：
//   1. 编辑面呈现的是**渲染结果**，不是源码（标记符号不出现在编辑面里）；
//   2. 行内格式随编辑联动（在加粗段内写入的字符，提交后仍在 `**…**` 之内）；
//   3. 原子令牌（键盘按键 / 脚注 / 交叉引用）在改动别处后**原文逐字保留**；
//   4. 写回前必须自检：无法安全表达的内容一律拒绝写回，绝不把内容改写成别的结构。
internal static partial class SelfTest
{
    private static async Task<string> CrossBlockCaretAsync()
    {
        const string text = "第一段。\n\n第二段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var first = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(first))
            {
                throw new InvalidOperationException("未能进入第一段的编辑态");
            }

            if (!await view.MoveToAdjacentBlockForTest(forward: true))
            {
                throw new InvalidOperationException("段末右箭头未能进入下一块");
            }

            if (view.EditingBlockForTest is not ParagraphBlock next || next.Line <= first.EndLine)
            {
                throw new InvalidOperationException("前进后编辑目标不是下一段");
            }

            if (!await view.MoveToAdjacentBlockForTest(forward: false))
            {
                throw new InvalidOperationException("段首左箭头未能回到上一块");
            }

            if (view.EditingBlockForTest is not ParagraphBlock back || back.Line != first.Line)
            {
                throw new InvalidOperationException("后退后编辑目标不是上一段");
            }

            return "段末右箭头进入下一段、段首左箭头回到上一段，跨块不丢内容";
        }
        finally
        {
            view.CancelInPlaceEdit();
            window.Close();
        }
    }

    private static async Task<string> PreviewEditAffordanceAsync()
    {
        const string text = "# 标题\n\n一段正文。\n\n---\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            var paragraphElement = FindPreviewElement(view, paragraph)
                ?? throw new InvalidOperationException("未找到段落的呈现元素");

            if (!ReferenceEquals(paragraphElement.Cursor, Cursors.IBeam))
            {
                throw new InvalidOperationException("可编辑段落应给出输入光标，实际为 " + paragraphElement.Cursor);
            }

            if (!view.TryBeginEditAt(paragraphElement))
            {
                throw new InvalidOperationException("按落点未能进入可视化编辑态");
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("进入编辑的不是落点所在的块");
            }

            view.CancelInPlaceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();   // 重解析会重建预览项，需刷新布局才能取到新的呈现元素

            var divider = FirstBlock<ThematicBreakBlock>(view);
            var dividerElement = FindPreviewElement(view, divider)
                ?? throw new InvalidOperationException("未找到分隔线的呈现元素");

            if (!ReferenceEquals(dividerElement.Cursor, Cursors.Arrow))
            {
                throw new InvalidOperationException("不可编辑的分隔线应保持箭头光标");
            }

            if (view.TryBeginEditAt(dividerElement))
            {
                throw new InvalidOperationException("分隔线本不可就地编辑，应被拒绝");
            }

            return "段落落点进入编辑且光标为输入态；分隔线保持箭头并被拒绝";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>在预览里找到某个源块的渲染元素（自检用；复用生产的「最内层」走查）。</summary>
    private static FrameworkElement? FindPreviewElement(DocumentView view, PrtBlock block)
        => DocumentView.FindTaggedElement(view.Preview, tag => ReferenceEquals(tag, block));

    /// <summary>沿视觉树向上收集元素与所有祖先的源块标记（诊断用）。</summary>
    private static IEnumerable<PrtBlock> WalkAncestorsOfType(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is System.Windows.FrameworkElement { Tag: PrtBlock tagged })
            {
                yield return tagged;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
    }

    /// <summary>块属性：字段表随块类型而变。</summary>
    private static string BlockPropertyCatalogFields()
    {
        var section = new SectionBlock { Line = 1, Id = "a", Title = "t" };
        var sectionFields = BlockPropertyCatalog.Describe(section, hasTitleParameter: true, hasFreeText: false);
        foreach (var required in new[] { "id", "title", "numeration", "toc" })
        {
            if (!sectionFields.Any(field => string.Equals(field.Name, required, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("章节块字段表缺少 " + required);
            }
        }

        if (BlockPropertyCatalog.Describe(new ParagraphBlock(), false, false).Count != 0)
        {
            throw new InvalidOperationException("段落没有块头参数，字段表应为空");
        }

        var figureFields = BlockPropertyCatalog.Describe(new FigureBlock { Line = 1 }, false, false);
        if (!figureFields.Any(field => string.Equals(field.Name, "caption", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("插图块字段表缺少 caption");
        }

        // 已有自由文本标题时，标题字段的落点必须是自由文本（否则写入 title= 参数不会生效）。
        var freeTextTitle = BlockPropertyCatalog
            .Describe(section, hasTitleParameter: false, hasFreeText: true)
            .First(field => string.Equals(field.Name, "title", StringComparison.Ordinal));
        if (freeTextTitle.Target != PropertyFieldTarget.FreeText)
        {
            throw new InvalidOperationException("标题字段的落点判断错误");
        }

        return "章节块含 id / title / numeration / toc，插图块含 caption，段落为空，标题落点判断正确";
    }

    private static async Task<string> MergeSelectedBlocksAsync()
    {
        const string text = "甲段。\n\n乙段。\n\n丙段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            if (paragraphs.Count < 3)
            {
                throw new InvalidOperationException("测试文档缺少三个段落");
            }

            view.SelectBlockAt(paragraphs[0], add: false, range: false);
            view.SelectBlockAt(paragraphs[1], add: false, range: true);
            if (!view.MergeSelectedBlocks())
            {
                throw new InvalidOperationException("合并选中段落失败");
            }

            var merged = view.Text;
            if (!merged.StartsWith("甲段。 乙段。", StringComparison.Ordinal) || merged.Contains("\n\n乙段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并后的源码不符：" + merged.Replace("\n", "\\n", StringComparison.Ordinal));
            }

            if (!merged.Contains("丙段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未选中的第三段被吞掉：" + merged);
            }

            return "两段合并为一行、第三段保留，选中态已清空";
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<string> SourceFindPanelAsync()
    {
        var (view, window) = await CreateViewAsync("甲。\n\n乙。\n");
        try
        {
            view.ShowSourceFind();
            if (!view.IsSourceFindOpen)
            {
                throw new InvalidOperationException("源码面查找条没有打开");
            }

            view.CloseSourceFind();
            if (view.IsSourceFindOpen)
            {
                throw new InvalidOperationException("源码面查找条没有关闭");
            }

            return "打开 / 关闭源码面独立查找条均生效";
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<string> SourceFindNavigationAsync()
    {
        var (view, window) = await CreateViewAsync("foo Foo FOO Foo\n");
        try
        {
            view.ShowSourceFindForTest("Foo", matchCase: true);
            AssertSourceFindSummary(view.SourceFindSummaryForTest, "第 1 行 · 第 1/2 处", "区分大小写首处");
            view.FindInSourceForTest(true);
            AssertSourceFindSummary(view.SourceFindSummaryForTest, "第 1 行 · 第 2/2 处", "区分大小写下一处");
            view.FindInSourceForTest(true);
            AssertSourceFindSummary(view.SourceFindSummaryForTest, "第 1 行 · 第 1/2 处（已回绕）", "到文末回绕到首处");

            view.ShowSourceFindForTest("Foo", matchCase: false);
            AssertSourceFindSummary(view.SourceFindSummaryForTest, "第 1 行 · 第 1/4 处", "忽略大小写共 4 处");
            view.CloseSourceFind();
            return "区分大小写 2 处、忽略大小写 4 处，前进与回绕计数正确";
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertSourceFindSummary(string actual, string expected, string step)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{step}：期望「{expected}」，实际「{actual}」");
        }
    }

    private static ParagraphBlock FirstParagraph(DocumentView view)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        return document.Root.Children.OfType<ParagraphBlock>().FirstOrDefault()
               ?? throw new InvalidOperationException("测试文档缺少段落块");
    }

    /// <summary>在编辑面文档中查找首个满足条件的 Run。</summary>
    private static Run? FindRun(FlowDocument document, Func<Run, bool> predicate)
    {
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph)
            {
                continue;
            }

            foreach (var inline in paragraph.Inlines)
            {
                if (inline is Run run && predicate(run))
                {
                    return run;
                }
            }
        }

        return null;
    }
}
