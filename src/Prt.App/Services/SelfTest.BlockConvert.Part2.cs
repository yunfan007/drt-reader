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
