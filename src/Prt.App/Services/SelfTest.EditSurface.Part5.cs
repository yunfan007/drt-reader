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
    private static async Task<string> EditSurfaceListItemWithChildRefusedAsync()
    {
        const string text = "- 第一项\n  条目内的续行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var list = FirstBlock<ListBlock>(view);
            var item = list.Items[0];
            if (item.Children.Count == 0)
            {
                throw new InvalidOperationException("夹具不成立：该条目应带续行子块");
            }

            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的编辑态");
            }

            view.InPlaceEditText = "只改正文";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("带子块的条目不应用被就地改写：" + view.Text);
            }

            view.CancelInPlaceEdit();
            return "带续行子块的条目被挡住，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>顶层跨行段落（无逐行前缀）：应正常写回，换行按块内换行保留。</summary>
    private static async Task<string> EditSurfaceMultiLineParagraphAsync()
    {
        const string text = "# 标题\n\n第一行\n第二行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            view.InPlaceEditText = "改后第一行\n改后第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("改后第一行\n改后第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行段落未正确写回：" + view.Text);
            }

            return "顶层跨行段落写回正确（块内换行保留）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>引用块里的段落：命中的应当是**该段落**（而非整个引用块），且提交后 `&gt; ` 前缀保留。</summary>
    private static async Task<string> EditSurfaceQuoteChildAsync()
    {
        const string text = "# 标题\n\n> 引用**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var quote = document.Root.Children.OfType<QuoteBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("测试文档缺少引用块");
            var paragraph = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("引用块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入项内块的可视化编辑态");
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("命中的不是引用块内的段落（未落到最内层块）");
            }

            if (!string.Equals(view.InPlaceEditText, "引用加粗文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "引用文字已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 引用文字已改。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交后引用前缀丢失或内容未写回：" + view.Text);
            }

            return "命中引用块内的段落，写回后 `> ` 前缀保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>列表条目：只改该条目正文，标记与其它条目不动。</summary>
    private static async Task<string> EditSurfaceListItemAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var list = document.Root.Children.OfType<ListBlock>().FirstOrDefault()
                       ?? throw new InvalidOperationException("测试文档缺少列表块");
            var target = list.Items.Count >= 2
                ? list.Items[1]
                : throw new InvalidOperationException("列表条目不足");

            if (!view.BeginInPlaceEdit(target))
            {
                throw new InvalidOperationException("未能进入列表条目的可视化编辑态");
            }

            if (!view.IsEditingBlock(target))
            {
                throw new InvalidOperationException("命中的不是该列表条目");
            }

            if (!string.Equals(view.InPlaceEditText, "第二项", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "第二项已改";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("- 第二项已改", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("条目正文未写回：" + view.Text);
            }

            if (!view.Text.Contains("- 第一项", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其它条目被误改：" + view.Text);
            }

            return "仅目标条目正文被替换，列表标记与其它条目原样保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 回归守护：强调与链接标记**之前的文字**必须排在其前。
    /// <para>
    /// 本次改造过程中发现并修复的既有缺陷：<c>ParseRange</c> 在这两类分支里先把节点入列、
    /// 之后才冲刷累积文字，导致「普通链接：[示例](url)。」被解析成「[示例](url)。普通链接：」。
    /// 该错序会让渲染后的语序错乱，也会使写回校验误判合法内容不可写回。
    /// </para>
    /// </summary>
    private static string InlineOrderPreserved()
    {
        var emphasis = InlineEditSurfaceText("前文**重点**后文");
        if (!string.Equals(emphasis, "前文重点后文", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("强调前的文字顺序错误：" + emphasis);
        }

        var link = InlineEditSurfaceText("普通链接：[示例站点](https://example.com/)。");
        if (!string.Equals(link, "普通链接：示例站点。", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("链接前的文字顺序错误：" + link);
        }

        var image = InlineEditSurfaceText("配图：![示意图](a.png) 说明");
        if (!image.StartsWith("配图：", StringComparison.Ordinal)
            || !image.EndsWith(" 说明", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("图片前的文字顺序错误：" + image);
        }

        return "强调 / 链接 / 图片三类的「前置文字」顺序均正确";
    }

    /// <summary>把一段行内标记的可见文字按投影顺序拼接（令牌取显示文本）。</summary>
    private static string InlineEditSurfaceText(string markup)
        => string.Concat(EditInlineProjector.ProjectFromMarkup(markup)
            .Select(run => run.Kind == EditInlineKind.Token ? run.Token?.DisplayText ?? string.Empty : run.Text));

    /// <summary>编辑面里应当是「这是加粗文字。」（不含 `**`），且加粗段确实呈粗体。</summary>
    private static async Task<string> EditSurfaceShowsRenderedTextAsync()
    {
        const string text = "# 标题\n\n这是**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (!view.IsInPlaceEditing || !view.IsPreviewScrollLocked)
            {
                throw new InvalidOperationException("编辑态下预览滚动未被锁定");
            }

            if (!string.Equals(view.InPlaceEditText, "这是加粗文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不是渲染结果：" + view.InPlaceEditText);
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");
            var boldRun = FindRun(editor.Document, run => run.FontWeight == FontWeights.Bold)
                          ?? throw new InvalidOperationException("加粗段在编辑面中未呈粗体");

            if (!string.Equals(boldRun.Text, "加粗", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("加粗段文本不符：" + boldRun.Text);
            }

            view.CancelInPlaceEdit();
            return "编辑面文本＝「这是加粗文字。」，加粗段呈粗体，滚动锁定生效";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>在加粗段内追加字符后提交，源码应仍是 `**加粗新**`。</summary>
    private static async Task<string> EditSurfaceFormatInheritanceAsync()
    {
        const string text = "# 标题\n\n这是**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");
            var boldRun = FindRun(editor.Document, run => run.FontWeight == FontWeights.Bold)
                          ?? throw new InvalidOperationException("编辑面中找不到加粗段");

            // 模拟「在加粗段内继续输入」：WPF 的输入落进当前 Run，格式随之继承。
            boldRun.Text += "新";

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("**加粗新**", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交后源码未保留加粗标记：" + view.Text);
            }

            if (view.IsInPlaceEditing || view.IsPreviewScrollLocked)
            {
                throw new InvalidOperationException("提交后编辑态 / 滚动锁定未解除");
            }

            return "新增字符继承加粗格式，写回为 `**加粗新**`";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>改动正文后，键盘按键 / 脚注 / 交叉引用三类令牌的原文应逐字保留。</summary>
    private static async Task<string> EditSurfaceTokenPreservationAsync()
    {
        const string text = "# 标题\n\n这是 [[kbd:Ctrl+S]] 与 ^[脚注] 与 [[ref:fig1]] 的段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");

            // 只改正文首段文字，令牌一字不动。
            var plain = FindRun(editor.Document, run => run.Text.StartsWith("这是", StringComparison.Ordinal))
                        ?? throw new InvalidOperationException("编辑面中找不到正文首段");
            plain.Text = "这里是 ";

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            foreach (var token in new[] { "[[kbd:Ctrl+S]]", "^[脚注]", "[[ref:fig1]]" })
            {
                if (!view.Text.Contains(token, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("令牌原文未保留：" + token + " / 源码=" + view.Text);
                }
            }

            return "三类令牌（键盘按键 / 脚注 / 交叉引用）原文逐字保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>行首 `//` 无法转义 → 走**降级**（行内代码保住字面写法）并给出说明；普通文字正常写回。</summary>
    private static string MarkupWriterGuardsUnsafeContent()
    {
        var softened = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("// 这不是注释") });
        if (!softened.Success)
        {
            throw new InvalidOperationException("行首 `//` 应走降级通道写回，实际被拒：" + softened.FailureReason);
        }

        if (!softened.Markup.StartsWith("`//`", StringComparison.Ordinal) || softened.Note.Length == 0)
        {
            throw new InvalidOperationException("降级结果或说明不符：『" + softened.Markup + "』／『" + softened.Note + "』");
        }

        // 无法降级的写法（反引号开头：行内代码里不能再放反引号）必须拒绝，并说明原因。
        var refused = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("``` 三连反引号") });
        if (refused.Success)
        {
            throw new InvalidOperationException("反引号开头的行应被拒绝写回，实际却通过了");
        }

        if (refused.FailureReason.Length == 0)
        {
            throw new InvalidOperationException("拒绝写回时未给出原因");
        }

        var plainResult = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("普通文字") });
        if (!plainResult.Success || !string.Equals(plainResult.Markup, "普通文字", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("普通文字写回异常：" + plainResult.FailureReason + plainResult.Markup);
        }

        return "行首 `//` 降级为「" + softened.Markup + "」并附说明；反引号开头被拒：「" + refused.FailureReason + "」";
    }

    /// <summary>含标记字符的文字应转义后可回读，且重复写回结果稳定。</summary>
    private static string MarkupWriterEscapingRoundTrip()
    {
        var runs = new[]
        {
            EditInline.NewText("价格 3*4=12，路径 C:\\temp"),
            EditInline.NewText("加粗", InlineFormat.Bold),
        };

        var first = InlineMarkupWriter.TryWrite(runs);
        if (!first.Success)
        {
            throw new InvalidOperationException("合法内容被拒绝写回：" + first.FailureReason);
        }

        // 回读 → 再写回：两次结果应完全相同（稳定），证明转义与格式标记可逆。
        var reparsed = EditInlineProjector.ProjectFromMarkup(first.Markup);
        var second = InlineMarkupWriter.TryWrite(reparsed);
        if (!second.Success || !string.Equals(first.Markup, second.Markup, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "写回稳定性不成立：首次=" + first.Markup + " 二次=" + second.Markup);
        }

        var visible = string.Concat(reparsed.Select(run => run.Kind == EditInlineKind.Token
            ? run.Token?.Markup ?? string.Empty
            : run.Text));
        if (!visible.Contains("3*4=12", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("回读后可见文字丢失标记字符：" + visible);
        }

        return "转义写回＝「" + first.Markup + "」，回读再写回逐字一致";
    }

    /// <summary>
    /// P1：行首守卫按**落点**判定——块级行首拒绝，只走行内解析的落点（单元格 / 列表项正文）放行；
    /// 且单行落点必须拒绝换行（否则会把表格行拆成两个块）。
    /// </summary>
    private static string MarkupWriterLineStartContext()
    {
        var runs = new[]
        {
            EditInline.NewText("// 这不是注释"),
            EditInline.NewText(" 以及 - 破折号"),
        };

        // 块级行首：`//` 会被解析成行注释，但 PRT 里没有它的字面写法 → 走**降级通道**
        // （行内代码保住字面写法，并给出说明）；只走行内解析的落点则直接放行、不需要降级。
        var block = InlineMarkupWriter.TryWrite(runs, MarkupTarget.BlockLines);
        if (!block.Success || block.Note.Length == 0)
        {
            throw new InvalidOperationException(
                "块级行首的 `//` 应走降级通道并附说明，实际：" + (block.Success ? "无说明" : block.FailureReason));
        }

        // 只走行内解析的落点：行首标记本来就不是结构 → 直接放行，**不**产生降级说明。
        var inline = InlineMarkupWriter.TryWrite(runs, MarkupTarget.InlineOnly);
        if (!inline.Success || inline.Note.Length != 0 || !inline.Markup.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("只走行内解析的落点应原样放行：" + inline.FailureReason + inline.Markup);
        }

        // 列表项正文：第 1 行只走行内解析 → 同样原样放行。
        var item = InlineMarkupWriter.TryWrite(runs, MarkupTarget.ListItemBody);
        if (!item.Success || item.Note.Length != 0)
        {
            throw new InvalidOperationException("列表项正文不该走降级通道：" + item.FailureReason);
        }

        // 无法降级的写法（反引号开头）在块级落点仍必须拒绝。
        var fence = InlineMarkupWriter.TryWrite(
            new[] { EditInline.NewText("``` 三连围栏") },
            MarkupTarget.BlockLines);
        if (fence.Success)
        {
            throw new InvalidOperationException("反引号开头的行在块级落点应被拒绝，实际却通过了");
        }

        // 单行落点（单元格 / 标题）不接受换行。
        var multi = InlineMarkupWriter.TryWrite(
            new[] { EditInline.NewText("甲\n乙") },
            MarkupTarget.InlineOnly);
        if (multi.Success)
        {
            throw new InvalidOperationException("单行落点应拒绝换行，实际却通过了");
        }

        return "块级行首走降级通道并附说明、行内落点原样放行、反引号开头仍拒绝、单行落点拒绝换行";
    }

    /// <summary>P1：列表项正文以 `//` 开头时按普通文字写回，条目数不变、回读仍得到同一段文字。</summary>
    private static async Task<string> ListItemLineStartLiteralAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var list = FirstBlock<ListBlock>(view);
            if (list.Items.Count < 2)
            {
                throw new InvalidOperationException("夹具列表条目不足");
            }

            var item = list.Items[1];
            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的可视化编辑态");
            }

            view.InPlaceEditText = "// 正文里的双斜杠";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("- // 正文里的双斜杠", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("列表项正文未写回字面行首标记：" + view.Text);
            }

            // 结构没变：仍是两个条目，且回读该条目仍得到同一段文字（没被当成注释丢掉）。
            var reparsed = FirstBlock<ListBlock>(view);
            if (reparsed.Items.Count != 2)
            {
                throw new InvalidOperationException("列表条目数被改坏：" + reparsed.Items.Count);
            }

            if (!view.BeginInPlaceEdit(reparsed.Items[1])
                || !string.Equals(view.InPlaceEditText, "// 正文里的双斜杠", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读列表项正文不一致：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "列表项正文里的 `//` 按普通文字写回，条目数与回读文字均正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：表格单元格以 `- ` 开头时按普通文字写回（单元格只走行内解析）。</summary>
}
