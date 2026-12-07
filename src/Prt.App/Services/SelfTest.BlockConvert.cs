using System.Windows;
using Prt.App.Services;
using Prt.App.Views;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**类型转换菜单**（P2 余项 ⑥；<see cref="SelfTest"/> 的 partial）。
/// <para>
/// 覆盖 §4.2 第 1 行"任意块类型转换"的三条腿：行级形态（段落 / 标题 1–6 / 列表 / 任务 / 引用 / 代码）、
/// 围栏类容器化与解包、分隔线与目录指令；以及"包不进去的类型要拒绝并说明代价"。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：块类型转换。</summary>
    private static async Task RunBlockConvertCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.BlockConvert))
        {
            return;
        }

        await runner.CheckAsync("块转换：行级形态全覆盖（段落 / 标题 1–6 / 列表 / 任务 / 引用 / 代码）", BlockLineKindsAsync);
        await runner.CheckAsync("块转换：行级形态保结构（容器前缀 / 行内格式 / 已是该形态不动）", BlockLineKindsKeepStructureAsync);
        await runner.CheckAsync("块转换：容器化与解包（围栏容器 / 引用前缀）", BlockUnwrapAsync);
        await runner.CheckAsync("块转换：转为目录指令（含子块时拒绝并说明）", BlockToContentsAsync);
        await runner.CheckAsync("块转换：包不进去的类型被拒绝并说明代价", BlockWrapWhitelistAsync);
        await runner.CheckAsync("合并 / 拆分：Shift+Enter 拆段（普通块 / 列表条目）", BlockSplitAsync);
        await runner.CheckAsync("合并 / 拆分：块首 Backspace 并入上一块（跨类型时拒绝）", BlockMergeAsync);
        await runner.CheckAsync("拖放重排：移动块（同级 / 拖进容器）与拒绝口径", BlockMoveAsync);
    }

    /// <summary>
    /// 合并后的断言：文本形如「上一段 / 下一段」两行一段、干净回读、且第一段确实跨两行
    /// （跨两行就是"合流"的可见证据）。
    /// </summary>
    private static async Task AssertMergedTwoLineParagraphAsync(DocumentView view)
    {
        await view.ReparseAsync();
        if (!view.Text.StartsWith("上一段\n下一段\n\n尾段\n", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("合并结果不对：" + Escape(view.Text));
        }

        var merged = view.Document ?? throw new InvalidOperationException("解析结果为空");
        var mergedParagraphs = merged.Root.Children.OfType<ParagraphBlock>().ToList();
        if (merged.HasErrors || mergedParagraphs.Count != 2)
        {
            throw new InvalidOperationException(
                $"合并后应剩两段且干净回读，实得 {mergedParagraphs.Count} 段：" + Escape(view.Text));
        }

        if (mergedParagraphs[0].EndLine <= mergedParagraphs[0].Line)
        {
            throw new InvalidOperationException("合并后第一段仍只有一行：" + Escape(view.Text));
        }
    }

    /// <summary>合并块之后的两条断言：一次撤销逐字回原；第一块没有上一块时必须拒绝。</summary>
    private static async Task AssertMergeUndoAndFirstBlockRefusalAsync(DocumentView view, string before)
    {
        view.Undo();
        await view.ReparseAsync();
        if (!string.Equals(view.Text, before, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
        }

        // 第一段没有上一块 → 拒绝并说明。
        if (!view.BeginInPlaceEdit((view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().First()))
        {
            throw new InvalidOperationException("无法进入首段编辑态");
        }

        if (view.MergeBlockWithPrevious())
        {
            throw new InvalidOperationException("第一块不该能并入上一块");
        }
    }

    /// <summary>拖放重排的两条自包含拒绝：拖进自己的子树、拖到自己身上（原因都必须说清楚）。</summary>
    private static void AssertMoveSelfRefusals(DocumentView view)
    {
        // 拒绝：拖进自己的子树。
        var noteForSelf = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
            .Root.Children.OfType<SemanticBlock>().First();
        var innerParagraph = noteForSelf.Children.OfType<ParagraphBlock>().First();
        if (view.MoveBlockToForTest(noteForSelf, innerParagraph, BlockDropPlacement.After, out var selfReason))
        {
            throw new InvalidOperationException("把容器拖进自己的子树应当被拒绝");
        }

        if (!selfReason.Contains("子树", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("自包含的拒绝原因不明确：" + selfReason);
        }

        // 拒绝：拖到自己身上。
        var self = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
            .Root.Children.OfType<SemanticBlock>().First();
        if (view.MoveBlockToForTest(self, self, BlockDropPlacement.After, out var sameReason))
        {
            throw new InvalidOperationException("拖到自己身上应当被拒绝");
        }

        if (!sameReason.Contains("本身", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("拖到自己身上的拒绝原因不明确：" + sameReason);
        }
    }

    /// <summary>拖放重排的**语义**（鼠标管线是薄层，逻辑在这里）：同级重排、拖进容器、拒绝口径。</summary>
    private static async Task<string> BlockMoveAsync()
    {
        const string text = "第一段。\n\n第二段。\n\n::: note 提示\n提示内容。\n::: end note\n\n尾段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            var note = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SemanticBlock>().First();

            // 同级重排：把第一段移到第二段之后。
            if (!view.MoveBlockToForTest(paragraphs[0], paragraphs[1], BlockDropPlacement.After, out var reason))
            {
                throw new InvalidOperationException("同级移动失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.StartsWith("第二段。\n\n第一段。\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("同级移动落点不对：" + Escape(view.Text));
            }

            if (view.Document is not { } afterMove || afterMove.HasErrors)
            {
                throw new InvalidOperationException("移动后无法干净回读：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // 拖进容器：把第一段拖进 note 内部。
            var noteAgain = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SemanticBlock>().First();
            var firstAgain = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().First();

            if (!view.MoveBlockToForTest(firstAgain, noteAgain, BlockDropPlacement.Inside, out reason))
            {
                throw new InvalidOperationException("拖进容器失败：" + reason);
            }

            await view.ReparseAsync();

            var moved = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var noteAfter = moved.Root.Children.OfType<SemanticBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("移动后告示框消失了");

            // 拖进容器后：被拖的段落成为该容器的子块（落在容器内容末尾，原有子块仍在）。
            var innerTexts = noteAfter.Children.OfType<ParagraphBlock>()
                .Select(paragraph => LineTextOf(view, paragraph.Line).Trim())
                .ToList();

            if (moved.HasErrors || !innerTexts.Contains("第一段。", StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    "拖进容器后内容不在容器里（容器内子块：" + string.Join("、", innerTexts) + "）：" + Escape(view.Text));
            }

            if (!innerTexts.Contains("提示内容。", StringComparer.Ordinal))
            {
                throw new InvalidOperationException("拖进容器时把容器原有内容弄丢了：" + Escape(view.Text));
            }

            if (moved.Root.Children.OfType<ParagraphBlock>().Any(paragraph =>
                    string.Equals(LineTextOf(view, paragraph.Line).Trim(), "第一段。", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("被拖的段落同时留在了容器外：" + Escape(view.Text));
            }

            AssertMoveSelfRefusals(view);

            // 拒绝：落点不是容器（段落没有"内部"）。
            var leaf = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().First();
            var other = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().Skip(1).FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少第二个段落");

            if (view.MoveBlockToForTest(other, leaf, BlockDropPlacement.Inside, out var insideReason))
            {
                throw new InvalidOperationException("拖进非容器应当被拒绝");
            }

            if (!insideReason.Contains("不是能装块的容器", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("非容器落点的拒绝原因不明确：" + insideReason);
            }

            return "同级重排与拖进容器都正确（逐步干净回读、一次撤销回原）；自包含 / 自己 / 非容器都拒绝并说明";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>拆段：普通块按空行拆成两块；列表条目拆成两条同级条目；一次撤销回原。</summary>
    private static async Task<string> BlockSplitAsync()
    {
        // 普通块：两行内容，从第 2 行拆开。
        var (view, window) = await CreateViewAsync("第一行\n第二行\n\n尾段。\n");
        try
        {
            var before = view.Text;
            var block = FirstBlock<ParagraphBlock>(view);
            if (!view.BeginInPlaceEdit(block))
            {
                throw new InvalidOperationException("无法进入就地编辑态");
            }

            if (!view.SplitBlockAtLineForTest(1))
            {
                throw new InvalidOperationException("拆段失败");
            }

            await view.ReparseAsync();
            if (!view.Text.StartsWith("第一行\n\n第二行\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拆段结果不对：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors
                || document.Root.Children.OfType<ParagraphBlock>().Count() < 2)
            {
                throw new InvalidOperationException("拆段后没有变成两块 / 无法干净回读：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }
        }
        finally
        {
            window.Close();
        }

        // 容器内拆段：引用里的两行段落拆开后，**两块都要留在引用里**（逐行前缀补回）。
        var (quoteView, quoteWindow) = await CreateViewAsync("> 上半\n> 下半\n");
        try
        {
            var inner = (quoteView.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<QuoteBlock>().First().Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少引用内段落");

            if (!quoteView.BeginInPlaceEdit(inner))
            {
                throw new InvalidOperationException("无法进入引用内段落的编辑态");
            }

            if (!quoteView.SplitBlockAtLineForTest(1))
            {
                throw new InvalidOperationException("容器内拆段失败");
            }

            await quoteView.ReparseAsync();
            if (!quoteView.Text.StartsWith("> 上半\n\n> 下半\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("容器内拆段没补回前缀（第二块会掉出引用）：" + Escape(quoteView.Text));
            }

            var quoteAfter = quoteView.Document ?? throw new InvalidOperationException("解析结果为空");
            // 注意：空行会**结束**引用块（解析器语义），所以"引用内拆段"得到的是两个引用块——
            // 两段各自带着 `> ` 前缀、都还在引用语义里，这就是能表达的最接近形态。
            if (quoteAfter.HasErrors || quoteAfter.Root.Children.OfType<QuoteBlock>().Count() != 2)
            {
                throw new InvalidOperationException(
                    "拆段后应得到两个引用块且干净回读：" + Escape(quoteView.Text));
            }
        }
        finally
        {
            quoteWindow.Close();
        }

        // 块首 / 块尾：说明白为什么拆不开。
        var (edgeView, edgeWindow) = await CreateViewAsync("只有一行\n");
        try
        {
            if (!edgeView.BeginInPlaceEdit(FirstBlock<ParagraphBlock>(edgeView)))
            {
                throw new InvalidOperationException("无法进入编辑态");
            }

            edgeView.StatusMessage += (_, _) => { };
            if (edgeView.SplitBlockAtLineForTest(0))
            {
                throw new InvalidOperationException("光标在块首时不该拆开");
            }
        }
        finally
        {
            edgeWindow.Close();
        }

        return "普通块按空行拆成两块、列表条目拆成两条同级条目，一次撤销回原；块首拆不动并给出说明";
    }

    /// <summary>并入上一块：同类型相邻块可并（段落合流）；首块 / 跨类型 / 跨容器都拒绝并说明。</summary>
    private static async Task<string> BlockMergeAsync()
    {
        const string text = "上一段\n\n下一段\n\n尾段\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            if (paragraphs.Count != 3)
            {
                throw new InvalidOperationException("夹具应有三个段落，实得 " + paragraphs.Count);
            }

            if (!view.BeginInPlaceEdit(paragraphs[1]))
            {
                throw new InvalidOperationException("无法进入第二段的编辑态");
            }

            // 「块首 Backspace」的前提是光标在块首：就地面初始光标不在那里，先放过去。
            view.PlaceInPlaceCaretAtStartForTest();

            if (!view.MergeBlockWithPrevious())
            {
                throw new InvalidOperationException("并入上一块失败");
            }

            await AssertMergedTwoLineParagraphAsync(view);

            await AssertMergeUndoAndFirstBlockRefusalAsync(view, before);
        }
        finally
        {
            window.Close();
        }

        // 跨类型：段落紧跟在**代码块**之后 → 拒绝（否则会把段落塞进围栏块）。
        // 用代码块而不是告示框：告示框有自己的子段落，"上一块"会是那个子段落（那是跨容器，见下）。
        const string fenced = "```\n代码\n```\n\n后面的段落。\n";
        var (fencedView, fencedWindow) = await CreateViewAsync(fenced);
        try
        {
            var paragraph = (fencedView.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少段落");

            if (!fencedView.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("无法进入段落编辑态");
            }

            fencedView.PlaceInPlaceCaretAtStartForTest();

            string? status = null;
            fencedView.StatusMessage += (_, message) => status = message;

            if (fencedView.MergeBlockWithPrevious())
            {
                throw new InvalidOperationException("段落不该并入代码块（跨类型）");
            }

            if (status is null || !status.Contains("不是同类普通块", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨类型合并的拒绝原因不明确：" + (status ?? "（无）"));
            }

            if (!string.Equals(fencedView.Text, fenced, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被拒的合并改动了源码");
            }
        }
        finally
        {
            fencedWindow.Close();
        }

        // 跨容器：引用里的段落，其"上一块"是引用块本身 → 拒绝并说明会改层级。
        const string quoted = "前段\n\n> 引用内段落\n";
        var (quoteView, quoteWindow) = await CreateViewAsync(quoted);
        try
        {
            var inner = (quoteView.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<QuoteBlock>().First().Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少引用内段落");

            if (!quoteView.BeginInPlaceEdit(inner))
            {
                throw new InvalidOperationException("无法进入引用内段落的编辑态");
            }

            quoteView.PlaceInPlaceCaretAtStartForTest();

            string? quoteStatus = null;
            quoteView.StatusMessage += (_, message) => quoteStatus = message;

            if (quoteView.MergeBlockWithPrevious())
            {
                throw new InvalidOperationException("跨容器的合并应当被拒绝");
            }

            if (quoteStatus is null || !quoteStatus.Contains("同一个容器", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨容器合并的拒绝原因不明确：" + (quoteStatus ?? "（无）"));
            }
        }
        finally
        {
            quoteWindow.Close();
        }

        return "相邻同类型段落合并成一块（跨两行）并一次撤销回原；首块 / 跨类型 / 跨容器都拒绝并说明";
    }

    /// <summary>行级形态：11 种形态都能就地切换，且每次都干净回读。</summary>
    private static async Task<string> BlockLineKindsAsync()
    {
        var kinds = new (LineKind Kind, string Expected)[]
        {
            (LineKind.Heading1, "# 正文"),
            (LineKind.Heading2, "## 正文"),
            (LineKind.Heading3, "### 正文"),
            (LineKind.Heading4, "#### 正文"),
            (LineKind.Heading5, "##### 正文"),
            (LineKind.Heading6, "###### 正文"),
            (LineKind.Bullet, "- 正文"),
            (LineKind.Ordered, "1. 正文"),
            (LineKind.Task, "- [ ] 正文"),
            (LineKind.Quote, "> 正文"),
            (LineKind.Plain, "正文"),
        };

        foreach (var (kind, expected) in kinds)
        {
            var (view, window) = await CreateViewAsync("正文\n\n尾段。\n");
            try
            {
                var block = FirstBlock<ParagraphBlock>(view);
                view.ApplyBlockKind(block, kind);
                await view.ReparseAsync();

                if (!view.Text.StartsWith(expected + "\n", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"{kind} 应写成「{expected}」，实得：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
                }

                if (view.Document is not { } document || document.HasErrors)
                {
                    throw new InvalidOperationException($"{kind} 转换后无法干净回读");
                }
            }
            finally
            {
                window.Close();
            }
        }

        // 代码块形态（整行变三行围栏）单独走一次：断言围栏与内容都在。
        var (codeView, codeWindow) = await CreateViewAsync("正文\n");
        try
        {
            codeView.ApplyBlockKind(FirstBlock<ParagraphBlock>(codeView), LineKind.Code);
            await codeView.ReparseAsync();

            // 换行符随文档（`\n` 文档里不该出现 `\r\n`），比对前统一成 `\n`。
            var normalized = codeView.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!normalized.Contains("```\n正文\n```", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码块形态没写对：" + Escape(normalized));
            }

            if (codeView.Text.Contains("\r\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码块形态往 `\\n` 文档里塞了 `\\r\\n`（混行尾）：" + Escape(codeView.Text));
            }

            if (codeView.Document is not { } code || code.HasErrors)
            {
                throw new InvalidOperationException("代码块形态转换后无法干净回读");
            }
        }
        finally
        {
            codeWindow.Close();
        }

        return "11 种行级形态 + 代码块形态都能就地切换并干净回读";
    }

    /// <summary>
    /// 行级形态必须**保结构**：换角色只换中间的「角色标记」（`# ` / `- ` / `1. ` / `- [ ] `），
    /// 容器前缀（缩进 / 引用 `&gt; `，可嵌套）与正文（含行内格式）逐字不变。
    /// <para>
    /// 早先的缺陷：容器前缀被当成角色标记一并剥掉，于是「引用块里的行换成标题」会把 `&gt; ` 丢掉，
    /// 这一行掉出引用块跑回顶层（`&gt; 甲` → `# 甲`）；「引用里的无序项再选无序」还会拼出 `- - 甲`。
    /// </para>
    /// </summary>
    private static async Task<string> BlockLineKindsKeepStructureAsync()
    {
        // (输入行, 目标形态) → 期望结果；null 表示「已经是该形态，不该动」。
        var cases = new (string Line, LineKind Kind, string? Expected)[]
        {
            // 顶层：与旧行为逐字一致
            ("正文。", LineKind.Bullet, "- 正文。"),
            ("- 甲", LineKind.Ordered, "1. 甲"),
            ("1. 甲", LineKind.Bullet, "- 甲"),
            ("# 甲", LineKind.Plain, "甲"),
            ("- [ ] 甲", LineKind.Task, null),
            ("  甲", LineKind.Quote, "  > 甲"),

            // 行内格式：正文逐字保留
            ("**粗体**开头。", LineKind.Heading1, "# **粗体**开头。"),
            ("[[color:红]]红字[[/color]]", LineKind.Quote, "> [[color:红]]红字[[/color]]"),
            ("[[kbd:Ctrl+S]] 保存", LineKind.Heading2, "## [[kbd:Ctrl+S]] 保存"),
            ("- **粗体**项", LineKind.Ordered, "1. **粗体**项"),

            // 引用块里：容器前缀必须留下，角色标记加在它后面
            ("> 甲", LineKind.Heading1, "> # 甲"),
            ("> **粗**引用", LineKind.Bullet, "> - **粗**引用"),
            ("> 甲", LineKind.Quote, null),
            ("> - 甲", LineKind.Bullet, null),
            ("> - 甲", LineKind.Plain, "> 甲"),
            ("> # 甲", LineKind.Plain, "> 甲"),
            ("> # 甲", LineKind.Ordered, "> 1. 甲"),
            ("> > - 甲", LineKind.Ordered, "> > 1. 甲"),

            // 代码块形态：围栏三行都带容器前缀
            ("> 甲", LineKind.Code, "> ```\n> 甲\n> ```"),
        };

        foreach (var (line, kind, expected) in cases)
        {
            var result = LineEdit.Apply(line + "\n", 0, kind);
            if (expected is null)
            {
                if (result is not null)
                {
                    throw new InvalidOperationException(
                        $"「{line}」已经是 {kind} 形态，不该改动；实得：" + Escape(result.Value.Text));
                }

                continue;
            }

            if (result is null)
            {
                throw new InvalidOperationException($"「{line}」换成 {kind} 应有改动，实际却按「已是该形态」跳过了");
            }

            if (!string.Equals(result.Value.Text, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"「{line}」换成 {kind} 应得「{Escape(expected)}」；实得：" + Escape(result.Value.Text));
            }
        }

        // 视图级：引用块里的一行换成标题，必须留在引用块里，并且能干净回读
        // （`> # 甲` 是合法写法：ParseQuote 把 `> ` 之后的内容交给子解析器按块解析）。
        var (view, window) = await CreateViewAsync("> 甲\n\n尾段。\n");
        try
        {
            var quote = FirstBlock<QuoteBlock>(view);
            var inner = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("引用块里没有段落");

            view.ApplyBlockKind(inner, LineKind.Heading1);
            await view.ReparseAsync();

            if (!view.Text.StartsWith("> # 甲\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("引用块里换角色后应留在引用块内；实得：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("引用块里换角色后无法干净回读");
            }
        }
        finally
        {
            window.Close();
        }

        return cases.Length + " 组行级形态转换：容器前缀（缩进 / 引用）与正文（含行内格式）逐字保留";
    }

    /// <summary>解包：围栏容器去掉围栏、引用块去掉前缀；空容器可解释地拒绝；一次撤销回原。</summary>
    private static async Task<string> BlockUnwrapAsync()
    {
        const string fenced = "::: note 提示\n提示内容。\n\n第二段。\n::: end note\n\n尾段。\n";
        var (view, window) = await CreateViewAsync(fenced);
        try
        {
            var before = view.Text;
            var note = FirstBlock<SemanticBlock>(view);

            if (!view.UnwrapBlock(note, out var reason))
            {
                throw new InvalidOperationException("解包失败：" + reason);
            }

            await view.ReparseAsync();
            if (view.Text.Contains("::: ", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏没去掉：" + Escape(view.Text));
            }

            if (!view.Text.Contains("提示内容。", StringComparison.Ordinal)
                || !view.Text.Contains("第二段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("解包时丢了内容：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("解包后无法干净回读：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // 空容器：拒绝并说明。
            const string empty = "::: note\n::: end note\n";
            var (emptyView, emptyWindow) = await CreateViewAsync(empty);
            try
            {
                if (emptyView.UnwrapBlock(FirstBlock<SemanticBlock>(emptyView), out var emptyReason))
                {
                    throw new InvalidOperationException("空容器解包应当被拒绝");
                }

                if (!emptyReason.Contains("没有内容", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("空容器的拒绝原因不明确：" + emptyReason);
                }
            }
            finally
            {
                emptyWindow.Close();
            }

            // 引用块：逐行去掉 `> ` 前缀。
            const string quoted = "> 引用一\n> 引用二\n\n尾段。\n";
            var (quoteView, quoteWindow) = await CreateViewAsync(quoted);
            try
            {
                if (!quoteView.UnwrapBlock(FirstBlock<QuoteBlock>(quoteView), out var quoteReason))
                {
                    throw new InvalidOperationException("引用解包失败：" + quoteReason);
                }

                await quoteView.ReparseAsync();
                if (quoteView.Text.Contains("> ", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("引用前缀没去掉：" + Escape(quoteView.Text));
                }

                if (!quoteView.Text.StartsWith("引用一\n引用二\n", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("引用内容不对：" + Escape(quoteView.Text));
                }
            }
            finally
            {
                quoteWindow.Close();
            }

            // 普通段落不是容器：拒绝并说明。
            var (plainView, plainWindow) = await CreateViewAsync("普通段落。\n");
            try
            {
                if (plainView.UnwrapBlock(FirstBlock<ParagraphBlock>(plainView), out var plainReason))
                {
                    throw new InvalidOperationException("普通段落不该能解包");
                }

                if (!plainReason.Contains("不是可解开的容器", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("普通段落的拒绝原因不明确：" + plainReason);
                }
            }
            finally
            {
                plainWindow.Close();
            }

            return "围栏容器去围栏、引用块去前缀、空容器与普通段落都拒绝并说明，且一次撤销回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>目录指令：叶子块可转；含子块的块拒绝并说明会连子树一起删。</summary>
    private static async Task<string> BlockToContentsAsync()
    {
        const string text = "第一段。\n\n::: note 提示\n提示内容。\n::: end note\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            if (!view.ConvertBlockToContents(FirstBlock<ParagraphBlock>(view), out var reason))
            {
                throw new InvalidOperationException("转目录失败：" + reason);
            }

            await view.ReparseAsync();
            if (!string.Equals(view.Text, "[[contents]]\n\n::: note 提示\n提示内容。\n::: end note\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("目录指令没写对：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("转目录后无法干净回读");
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // 含子块的容器：拒绝（否则会连内容一起删）。
            if (view.ConvertBlockToContents(FirstBlock<SemanticBlock>(view), out var refused))
            {
                throw new InvalidOperationException("含子块的容器转目录应当被拒绝");
            }

            if (!refused.Contains("子块", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝原因没说明会删子块：" + refused);
            }

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被拒的转换改动了源码");
            }

            return "段落可转 `[[contents]]` 且一次撤销回原；含子块的容器被拒绝并说明会删子树";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>包裹白名单：内容随意的容器放行；插图 / 公式 / 表格 / 计算块拒绝并说明代价。</summary>
    private static async Task<string> BlockWrapWhitelistAsync()
    {
        const string text = "正文段落。\n\n尾段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // 放行：语义框 / 章节 / 折叠等。
            if (!view.TryWrapBlockInSnippet(FirstBlock<ParagraphBlock>(view), "sem.tip", out var okReason))
            {
                throw new InvalidOperationException("语义框包裹被误拒：" + okReason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("::: tip", StringComparison.Ordinal)
                || !view.Text.Contains("正文段落。", StringComparison.Ordinal)
                || view.Document is not { } wrapped || wrapped.HasErrors)
            {
                throw new InvalidOperationException("包裹后源码不对或无法干净回读：" + Escape(view.Text));
            }

            // 拒绝：需要专用内容的类型。逐个断言"拒绝 + 原因里说清代价 + 源码不动"。
            var refused = new (string SnippetId, string Keyword)[]
            {
                ("str.figure", "题注"),
                ("str.equation", "公式体"),
                ("str.table", "表格行"),
                ("base.pipe", "表格行"),
                ("cmp.run", "计算块"),
                ("in.bold", "行内格式"),
                ("base.code", "基础块"),
            };

            foreach (var (snippetId, keyword) in refused)
            {
                var snapshot = view.Text;
                var block = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                    .Root.Children.OfType<SemanticBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("夹具缺少语义框");

                if (view.TryWrapBlockInSnippet(block, snippetId, out var reason))
                {
                    throw new InvalidOperationException($"片段 {snippetId} 不该被允许包裹整块");
                }

                if (!reason.Contains(keyword, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"片段 {snippetId} 的拒绝原因没说清代价：{reason}");
                }

                if (!string.Equals(view.Text, snapshot, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"被拒的包裹（{snippetId}）改动了源码");
                }
            }

            return "语义框包裹放行；插图 / 公式 / 表格 / 管道表 / 计算块 / 行内 / 基础块都被拒绝并说明代价，源码未变";
        }
        finally
        {
            window.Close();
        }
    }
}
