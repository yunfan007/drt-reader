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
    private const string BlockSelectionFixture = "# 标题\n\n第一段。\n\n第二段。\n\n- 甲\n- 乙\n";

    /// <summary>自检用例组：块选区与块级操作。</summary>
    private static async Task RunBlockSelectionCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.BlockSelection))
        {
            return;
        }

        await runner.CheckAsync("块选区：单击单选 / Ctrl 加减选 / Shift 连选 / Esc 清除", BlockSelectionModelAsync);
        await runner.CheckAsync("块选区：Delete 删除选中的块，一次撤销逐字回原", BlockSelectionDeleteAsync);
        await runner.CheckAsync("块选区：删除章节块连同整棵子树", BlockSelectionDeleteSubtreeAsync);
        await runner.CheckAsync("块选区：Ctrl+C / Ctrl+V 走块级剪贴板（复制到其后）", BlockSelectionClipboardAsync);
        await runner.CheckAsync("块选区：Tab / Shift+Tab 批量升降层级", BlockSelectionIndentAsync);
        await runner.CheckAsync("块选区：空选区时拒绝并给出可读原因", BlockSelectionEmptyRefusalAsync);
        await runner.CheckAsync("块插入：位置四选一（上方 / 下方 / 容器末尾 / 容器内部）", BlockInsertPositionsAsync);
        await runner.CheckAsync("块插入：行内片段无选区时拒绝；非容器不能插入内部", BlockInsertRefusalsAsync);
        await runner.CheckAsync("块插入：末尾插入另起一段（末行是纯文本时不粘接）", SnippetInsertAtEndSeparatedAsync);
        await runner.CheckAsync("块级剪贴板：粘贴落点按目标结构适配（容器内自动补前缀）", BlockClipboardPlacementAsync);
        await runner.CheckAsync("撤销边界：编辑面取消不污染源码栈，提交后一次撤销回原", UndoBoundaryAsync);
    }

    /// <summary>
    /// 「追加到所在容器末尾」落在文档末尾时，新块必须先另起一段。
    /// <para>
    /// 块与块靠空行分界：少了那一行，新块的围栏会被解析成最后一行的**续行**，
    /// 结果是整块"消失"进那段话里，而且不报任何错——用户看到的就是"插入没反应"。
    /// 夹具刻意只有一行无格式纯文本：末行若是围栏块，围栏本身已构成块边界，这个缺陷看不出来。
    /// </para>
    /// </summary>
    private static async Task<string> SnippetInsertAtEndSeparatedAsync()
    {
        const string text = "只有一行纯文本。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstBlock<ParagraphBlock>(view);
            if (!view.InsertSnippetAtForTest(paragraph, "sem.info", BlockInsertPosition.End, out var reason))
            {
                throw new InvalidOperationException("末尾插入被拒绝：" + reason);
            }

            await view.ReparseAsync();

            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (document.HasErrors)
            {
                throw new InvalidOperationException("末尾插入后无法干净回读");
            }

            // 新块必须**独立成块**：语义框出现，而原来那一行仍是一个段落、没有被吞并。
            var semantic = document.Root.Children.OfType<SemanticBlock>().FirstOrDefault();
            if (semantic is null)
            {
                throw new InvalidOperationException(
                    "末尾插入的语义框没成块（多半被解析成上一行的续行）：" + Escape(view.Text));
            }

            var paragraphs = document.Root.Children.OfType<ParagraphBlock>().ToList();
            if (paragraphs.Count != 1)
            {
                throw new InvalidOperationException("原文本行被并进了别的块（段落数 " + paragraphs.Count + "）：" + Escape(view.Text));
            }

            // 分隔必须是空行：前后各留一个换行。
            if (!view.Text.Contains("\n\n::: info", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("新块与上一行之间没有空行分隔：" + Escape(view.Text));
            }
        }
        finally
        {
            window.Close();
        }

        return "末尾插入自动另起一段（空行分隔），新块独立成块、原文本行未被并走";
    }

    /// <summary>§4.8 第 2 行：粘贴落点按目标结构自动适配——粘到容器内的块之后要带容器前缀。</summary>
    private static async Task<string> BlockClipboardPlacementAsync()
    {
        const string text = "普通段落。\n\n> 引用内段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var outer = document.Root.Children.OfType<ParagraphBlock>().First();
            var inner = document.Root.Children.OfType<QuoteBlock>().First()
                .Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少引用内段落");

            // 复制外层段落。
            view.SelectBlockForTest(outer);
            if (!await RetryClipboardAsync(() => view.CopySelectedBlocks()))
            {
                throw new InvalidOperationException("复制失败（剪贴板可能被其他进程占用）");
            }

            // 粘到**引用内**的段落之后：新段落必须带 `> ` 前缀（否则会掉出引用）。
            view.SelectBlockForTest(inner);
            if (!await RetryClipboardAsync(() => view.PasteAfterSelectedBlocks()))
            {
                throw new InvalidOperationException("粘贴失败（剪贴板可能被其他进程占用）");
            }

            await view.ReparseAsync();

            // 粘进引用后：新行带 `> ` 前缀、与引用内既有段落相邻。
            // 注意 PRT 语义：引用内相邻两行属**同一段**（空行会结束引用，所以引用里表达不了两段），
            // 因此可表达的结果就是"该段落变成两行"——断言这一点，而不是硬要求两个段落。
            if (!view.Text.Contains("> 引用内段落。\n> 普通段落。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "粘进容器的段落没带容器前缀（掉出引用了）：" + Escape(view.Text));
            }

            var quote = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<QuoteBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("粘贴后引用块消失了");
            var innerParagraph = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("引用里没有段落");

            if (innerParagraph.EndLine <= innerParagraph.Line)
            {
                throw new InvalidOperationException("粘贴后引用内段落仍只有一行：" + Escape(view.Text));
            }

            // 顶层不该多出一个没有引用前缀的段落（粘贴内容必须留在容器里）。
            var topLevelParagraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>()
                .Count(paragraph => LineTextOf(view, paragraph.Line).Trim() == "普通段落。");
            if (topLevelParagraphs != 1)
            {
                throw new InvalidOperationException(
                    "粘贴的内容跑到了容器外面（顶层出现 " + topLevelParagraphs + " 个同名段落）：" + Escape(view.Text));
            }

            if (view.Document is not { } after || after.HasErrors)
            {
                throw new InvalidOperationException("粘贴后无法干净回读：" + Escape(view.Text));
            }

            return "粘到引用内的段落之后自动补 `> ` 前缀（留在容器内）且干净回读";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// §4.8 第 4 行：撤销边界——编辑面内的撤销只在编辑态内生效，
    /// **取消（Esc）不往源码栈里塞任何条目**；提交则恰好一步。
    /// </summary>
    private static async Task<string> UndoBoundaryAsync()
    {
        const string text = "原有段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            if (view.Editor.CanUndo)
            {
                throw new InvalidOperationException("刚载入的文档不该有可撤销的编辑");
            }

            // 就地编辑 → 改字 → Esc 取消：源码一字不动，源码栈也不该多出条目。
            var block = FirstBlock<ParagraphBlock>(view);
            if (!view.BeginInPlaceEdit(block))
            {
                throw new InvalidOperationException("无法进入就地编辑态");
            }

            view.InPlaceEditText = "改过的文字";
            view.CancelInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("取消后源码被改动了：" + Escape(view.Text));
            }

            if (view.Editor.CanUndo)
            {
                throw new InvalidOperationException("取消的就地编辑不该在源码栈里留下条目");
            }

            // 提交：源码变化，且**一次**撤销逐字回原（提交 = 一步）。
            var again = FirstBlock<ParagraphBlock>(view);
            if (!view.BeginInPlaceEdit(again))
            {
                throw new InvalidOperationException("无法再次进入就地编辑态");
            }

            view.InPlaceEditText = "提交后的文字";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("提交后的文字", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交没写回：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有回到提交前：" + Escape(view.Text));
            }

            // 重做（Ctrl+Y / 菜单「重做」）同样汇入源码栈：撤销之后应能一步redo回来。
            view.Redo();
            await view.ReparseAsync();
            if (!view.Text.Contains("提交后的文字", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("重做没有回到提交后的内容：" + Escape(view.Text));
            }

            return "取消不污染源码撤销栈；提交后一次撤销逐字回原，重做一步回到提交后（提交 = 一步）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>位置四选一：上方 / 下方 / 所在容器末尾 / 该块内部，各自落到正确的位置且干净回读。</summary>
    private static async Task<string> BlockInsertPositionsAsync()
    {
        const string text = "# 标题\n\n第一段。\n\n::: note 提示\n提示内容。\n::: end note\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstBlock<ParagraphBlock>(view);
            var note = FirstBlock<SemanticBlock>(view);

            // 上方：新块落在第一段之前。
            if (!view.InsertSnippetAtForTest(paragraph, "sem.tip", BlockInsertPosition.Above, out var reason))
            {
                throw new InvalidOperationException("上方插入失败：" + reason);
            }

            await view.ReparseAsync();
            var tipIndex = view.Text.IndexOf("::: tip", StringComparison.Ordinal);
            var paragraphIndex = view.Text.IndexOf("第一段。", StringComparison.Ordinal);
            if (tipIndex < 0 || paragraphIndex < 0 || tipIndex > paragraphIndex)
            {
                throw new InvalidOperationException("上方插入落点不对：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } afterTip || afterTip.HasErrors)
            {
                throw new InvalidOperationException("上方插入后源码无法干净回读");
            }

            // 内部：新块落在 `::: note` 之内、`::: end note` 之前。
            // 注意两点：① 上一步刚插进来的 `::: tip` 也是语义块，所以按**标题**取回原来的 note；
            // ② 这里用**基础块**（代码块）而不是再套一个语义块——语义块套语义块会踩标准的嵌套矩阵。
            var noteAfterTip = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SemanticBlock>()
                .FirstOrDefault(block => string.Equals(block.Title, "提示", StringComparison.Ordinal))
                ?? throw new InvalidOperationException("插入了提示块之后找不到原来的 note 块");

            if (!view.InsertSnippetAtForTest(noteAfterTip, "base.code", BlockInsertPosition.Inside, out reason))
            {
                throw new InvalidOperationException("内部插入失败：" + reason);
            }

            await view.ReparseAsync();
            var insideCode = view.Text.IndexOf("```", StringComparison.Ordinal);
            var endNoteIndex = view.Text.IndexOf("::: end note", StringComparison.Ordinal);

            if (insideCode < 0 || endNoteIndex < 0 || insideCode > endNoteIndex)
            {
                throw new InvalidOperationException("内部插入没落在容器内：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } afterInside || afterInside.HasErrors)
            {
                throw new InvalidOperationException("内部插入后源码无法干净回读");
            }

            // 末尾（顶层块 → 文档末尾）：新块落在最后。
            if (!view.InsertSnippetAtForTest(FirstBlock<ParagraphBlock>(view), "sem.info", BlockInsertPosition.End, out reason))
            {
                throw new InvalidOperationException("末尾插入失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.TrimEnd().EndsWith("::: end info", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("末尾插入没落在文档末尾：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            // 下方：与"上方"对称，落在该块之后。
            var beforeBelow = view.Text;
            if (!view.InsertSnippetAtForTest(FirstBlock<ParagraphBlock>(view), "sem.warning", BlockInsertPosition.Below, out reason))
            {
                throw new InvalidOperationException("下方插入失败：" + reason);
            }

            await view.ReparseAsync();
            var warningIndex = view.Text.IndexOf("::: warning", StringComparison.Ordinal);
            var firstParagraphIndex = view.Text.IndexOf("第一段。", StringComparison.Ordinal);
            if (warningIndex < 0 || firstParagraphIndex < 0 || warningIndex < firstParagraphIndex)
            {
                throw new InvalidOperationException("下方插入落点不对：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            // 一步一撤销：最后一次插入一次撤销即回原。
            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, beforeBelow, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            return "上方 / 内部 / 末尾 / 下方四种落点都正确，且一次撤销逐字回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>插入的拒绝口径：行内片段没选区、非容器不能插入内部——都要给出可读原因。</summary>
    private static async Task<string> BlockInsertRefusalsAsync()
    {
        const string text = "# 标题\n\n第一段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var paragraph = FirstBlock<ParagraphBlock>(view);

            if (view.InsertSnippetAtForTest(paragraph, "in.bold", BlockInsertPosition.Above, out var inlineReason))
            {
                throw new InvalidOperationException("行内片段在没有选区时不该插入成功");
            }

            if (!inlineReason.Contains("行内片段", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("行内片段被拒时原因不明确：" + inlineReason);
            }

            if (view.InsertSnippetAtForTest(paragraph, "sem.tip", BlockInsertPosition.Inside, out var insideReason))
            {
                throw new InvalidOperationException("段落不是容器，不该允许插入内部");
            }

            if (!insideReason.Contains("容器", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("插入内部被拒时原因不明确：" + insideReason);
            }

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被拒的插入改动了源码");
            }

            return "行内片段无选区 / 非容器插入内部都被拒绝并说明原因，源码未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>选区的建立与清除：单选、Ctrl 加/减选、Shift 连选（按文档顺序整段选）、Esc 清除。</summary>
    private static async Task<string> BlockSelectionModelAsync()
    {
        var (view, window) = await CreateViewAsync(BlockSelectionFixture);
        try
        {
            var (_, paragraphs, list, items) = SplitFixture(view);
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            view.SelectBlockForTest(paragraphs[0]);
            if (view.SelectedBlockCount != 1 || !view.IsBlockSelected(paragraphs[0]))
            {
                throw new InvalidOperationException("单击应只选中一个块");
            }

            if (status is null || !status.Contains("已选中", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("选中后状态栏未给出反馈：" + (status ?? "（无）"));
            }

            view.SelectBlockForTest(paragraphs[1], add: true);
            if (view.SelectedBlockCount != 2)
            {
                throw new InvalidOperationException("Ctrl 加选后应为 2 个，实得 " + view.SelectedBlockCount);
            }

            view.SelectBlockForTest(paragraphs[1], add: true);
            if (view.SelectedBlockCount != 1 || view.IsBlockSelected(paragraphs[1]))
            {
                throw new InvalidOperationException("Ctrl 再点一次应减选，实得 " + view.SelectedBlockCount);
            }

            // Shift 连选：锚点是"最后单击的块"（第二段），连到条目乙 → 第二段 / 列表 / 甲 / 乙 共 4 个。
            view.SelectBlockForTest(items[1], range: true);
            if (view.SelectedBlockCount != 4)
            {
                throw new InvalidOperationException("Shift 连选应选中 4 个（第二段·列表·甲·乙），实得 " + view.SelectedBlockCount);
            }

            if (!view.ClearBlockSelectionForTest() || view.SelectedBlockCount != 0)
            {
                throw new InvalidOperationException("清除选区失败");
            }

            if (list.Items.Count != 2)
            {
                throw new InvalidOperationException("选区操作不该改动源码（条目数变了）");
            }

            return "单选 / Ctrl 加减选 / Shift 连选 4 个 / 清除都正确，且不改动源码";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>删除选中的块：连同各自区间删干净，且**一次撤销**逐字回到原状（一步一撤销）。</summary>
    private static async Task<string> BlockSelectionDeleteAsync()
    {
        var (view, window) = await CreateViewAsync(BlockSelectionFixture);
        try
        {
            var before = view.Text;
            var (_, paragraphs, list, _) = SplitFixture(view);

            view.SelectBlockForTest(paragraphs[1]);
            view.SelectBlockForTest(list, add: true);

            if (!view.DeleteSelectedBlocks())
            {
                throw new InvalidOperationException("删除选中块失败");
            }

            await view.ReparseAsync();

            if (view.Text.Contains("第二段", StringComparison.Ordinal)
                || view.Text.Contains("- 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("选中的块没删干净：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (!view.Text.Contains("第一段", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未选中的块被误删：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            if (view.Document is not { } after || after.HasErrors)
            {
                throw new InvalidOperationException("删除后源码无法干净回读（回读等价不成立）");
            }

            var parsed = view.Document.Root.Children.OfType<ListBlock>().ToList();
            if (parsed.Count != 0)
            {
                throw new InvalidOperationException("列表没被删掉");
            }

            // 一步一撤销：整批删除必须一次撤销就逐字回原。
            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "一次撤销没有逐字回原：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            return "删除 2 个选中块后源码干净回读，一次撤销逐字回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>删除章节块：连同整棵子树（含结束围栏）一起删，不留半截围栏。</summary>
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
