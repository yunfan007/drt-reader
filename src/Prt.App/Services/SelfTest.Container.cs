using System.Windows;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**容器与文档级**（P4；<see cref="SelfTest"/> 的 partial）。
/// <para>覆盖 §4.5（块选区包裹、容器属性、章节层级）与 §4.6 / §4.7 的降级说明与参数面板。</para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：容器与文档级。</summary>
    private static async Task RunContainerCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Container))
        {
            return;
        }

        await runner.CheckAsync("容器：块选区包裹（多选一段包进同一容器，非连续时拒绝）", WrapSelectionAsync);
        await runner.CheckAsync("容器属性：标签页名与整表对齐可改（写回块头行）", ContainerPropertiesAsync);
        await runner.CheckAsync("章节层级：降为上一章的下一级 / 升到上一层", SectionLevelAsync);
        await runner.CheckAsync("降级说明：公式块与计算块的面板带第 13 章提示", DegradationNoteAsync);
        await runner.CheckAsync("文档属性面板：改标题 / 主题 / 语言并保留其它 meta 键（一步撤销）", DocumentMetaAsync);
        await runner.CheckAsync("插图：换图片引用 / 换对齐 / 题注增删（各一次撤销）", FigureEditAsync);
        await runner.CheckAsync("文档级：目录指令面板 / 脚注插入 / 页签就地改名（各一次撤销）", DocumentLevelEditAsync);
        await runner.CheckAsync("围栏元数据：标记字符 / 长度 / 是否闭合由解析器给出", CodeFenceMetadataAsync);
    }

    /// <summary>P4 收尾（映射层围栏区间）：`CodeBlock` 的围栏标记、长度与闭合状态由解析器给出。</summary>
    private static async Task<string> CodeFenceMetadataAsync()
    {
        const string text = "```csharp\nvar a = 1;\n```\n\n~~~~\n波浪正文\n~~~~\n\n```\n没有结束围栏\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var codes = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<CodeBlock>().ToList();
            if (codes.Count != 3)
            {
                throw new InvalidOperationException("应有 3 个代码块，实得 " + codes.Count);
            }

            if (codes[0].FenceMarker != '`' || codes[0].FenceLength != 3 || !codes[0].FenceClosed)
            {
                throw new InvalidOperationException(
                    $"第一个代码块的围栏元数据不对：{codes[0].FenceMarker} / {codes[0].FenceLength} / {codes[0].FenceClosed}");
            }

            if (codes[1].FenceMarker != '~' || codes[1].FenceLength != 4 || !codes[1].FenceClosed)
            {
                throw new InvalidOperationException(
                    $"波浪围栏块的元数据不对：{codes[1].FenceMarker} / {codes[1].FenceLength} / {codes[1].FenceClosed}");
            }

            if (codes[2].FenceClosed)
            {
                throw new InvalidOperationException("未闭合的代码块被标成了已闭合");
            }

            return "围栏标记 / 长度 / 闭合状态与解析器一致（含四个波浪的加长围栏与未闭合块）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.6 第 1 行：插图的"路径与属性可改，图片本体只读"。</summary>
    private static async Task<string> FigureEditAsync()
    {
        const string text = "::: figure id=\"fig-1\"\n![旧图](old.png)\n::: end figure\n\n尾段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var figure = FirstBlock<FigureBlock>(view);
            if (!view.TryReadFigureImageForTest(figure, out var alt, out var src, out _)
                || alt != "旧图" || src != "old.png")
            {
                throw new InvalidOperationException($"读到的图片引用不对：{alt} / {src}");
            }

            if (!view.ReplaceFigureImageForTest(figure, "新图", "./img/new.png", "悬停", out var reason))
            {
                throw new InvalidOperationException("替换图片失败：" + reason);
            }

            await view.ReparseAsync();
            var replaced = FirstBlock<FigureBlock>(view);
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (document.HasErrors
                || !view.TryReadFigureImageForTest(replaced, out alt, out src, out var title)
                || alt != "新图" || src != "./img/new.png" || title != "悬停")
            {
                throw new InvalidOperationException("替换后的图片引用不对：" + view.Text);
            }

            view.Undo();
            await view.ReparseAsync();
            if (!view.Text.Contains("old.png", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有回到原图片引用：" + view.Text);
            }

            // 对齐：标准 9.4 未把 align 列进 figure 的语义参数，但块头参数是通用的（与表格同形）。
            var aligned = FirstBlock<FigureBlock>(view);
            if (!view.ApplyBlockPropertiesForTest(aligned, [new HeaderUpdate("align", "center")]))
            {
                throw new InvalidOperationException("插图对齐没有写回");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("align=", StringComparison.Ordinal)
                || !view.Text.Contains("center", StringComparison.Ordinal)
                || view.Document?.HasErrors != false)
            {
                throw new InvalidOperationException("对齐参数没有写进块头：" + view.Text);
            }

            view.Undo();
            await view.ReparseAsync();

            // 题注增删。
            var forCaption = FirstBlock<FigureBlock>(view);
            view.SetFigureCaption(forCaption, remove: false);
            await view.ReparseAsync();
            if (!view.Text.Contains("caption=", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("加题注没有写回：" + view.Text);
            }

            view.SetFigureCaption(FirstBlock<FigureBlock>(view), remove: true);
            await view.ReparseAsync();
            if (view.Text.Contains("caption=", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删题注没有写回：" + view.Text);
            }

            return "图片引用可替换（alt/src/标题）、对齐可写块头、题注可增删；各步一次撤销";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.7 第 2、3 行与 §4.5 第 2 行：目录指令面板、脚注插入、页签就地改名。</summary>
    private static async Task<string> DocumentLevelEditAsync()
    {
        const string text = "第一段。\n\n[[contents depth=1]]\n\n::: tabs\n::: tab name=\"旧名\"\n第一页。\n::: end tab\n::: end tabs\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            if (!view.ApplyContentsPayloadForTest(2, numbered: true, out var contentsReason))
            {
                throw new InvalidOperationException("目录指令面板写回失败：" + contentsReason);
            }

            await view.ReparseAsync();
            if (view.Document?.HasErrors != false
                || !view.Text.Contains("depth=2", StringComparison.Ordinal)
                || !view.Text.Contains("numbered", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("目录指令没有改对：" + view.Text);
            }

            view.Undo();
            await view.ReparseAsync();
            if (!view.Text.Contains("depth=1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("目录指令一次撤销没有回原：" + view.Text);
            }

            // 页签就地改名（双击后提交走同一条路）。页签块嵌在 `::: tabs` 里，按后代找。
            var tab = ((view.Document ?? throw new InvalidOperationException("解析结果为空"))
                    .Root.Children.OfType<LayoutBlock>()
                    .SelectMany(layout => layout.TabItems)
                    .FirstOrDefault())
                ?? throw new InvalidOperationException("测试文档缺少 TabBlock");
            if (!view.RenameTabForTest(tab, "新名"))
            {
                throw new InvalidOperationException("页签改名没有写回");
            }

            await view.ReparseAsync();
            var renamed = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<LayoutBlock>()
                .SelectMany(layout => layout.TabItems)
                .FirstOrDefault();
            if (view.Document?.HasErrors != false || renamed?.Name != "新名")
            {
                throw new InvalidOperationException("页签名没有改成：" + view.Text);
            }

            view.Undo();
            await view.ReparseAsync();

            // 脚注：面板里填正文 → 插入到落点块末尾。
            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            if (!view.InsertFootnoteForTest("这是脚注", paragraphs[0]))
            {
                throw new InvalidOperationException("脚注没有插入");
            }

            await view.ReparseAsync();
            var footnotes = (view.Document ?? throw new InvalidOperationException("解析结果为空")).Structure.Footnotes;
            if (view.Document?.HasErrors != false
                || footnotes.Count != 1
                || !string.Equals(footnotes[0].Content, "这是脚注", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("脚注没有进结构：" + view.Text);
            }

            view.Undo();
            await view.ReparseAsync();
            if (view.Text.Contains("^[这是脚注]", StringComparison.Ordinal)
                || view.Text.Contains("[^这是脚注]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("脚注一次撤销没有回原：" + view.Text);
            }

            return "目录指令层级 / 编号可改、页签名可就地改、脚注可插入并进结构；各步一次撤销";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// §4.7 第 1 行：文首 `::: meta` 的属性面板——只动面板管的那几个键，
    /// 其余键（`custom.*`、术语表…）原样保留；一次应用 = 一步撤销。
    /// </summary>
    private static async Task<string> DocumentMetaAsync()
    {
        const string text = "::: meta\n"
                            + "title: 旧标题\n"
                            + "author: 甲\n"
                            + "custom.dept: Dfrisc 俱乐部科技工作团\n"
                            + "glossary: PRT: 一种标记语言\n"
                            + "::: end meta\n"
                            + "\n"
                            + "# 正文标题\n";

        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var current = view.ReadDocumentProperties();
            if (!string.Equals(current.Title, "旧标题", StringComparison.Ordinal)
                || !string.Equals(current.Authors, "甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "面板没有读到现有 meta：" + current.Title + " / " + current.Authors);
            }

            if (!view.ApplyDocumentPropertiesForTest(
                    current with
                    {
                        Title = "新标题",
                        Theme = "dark",
                        Language = "zh-CN",
                        StrictText = "false",
                        Authors = "甲，乙",
                    },
                    out var reason))
            {
                throw new InvalidOperationException("文档属性写回失败：" + reason);
            }

            await view.ReparseAsync();
            var metadata = (view.Document ?? throw new InvalidOperationException("解析结果为空")).Metadata;
            if (view.Document.HasErrors)
            {
                throw new InvalidOperationException("写回后无法干净回读：" + view.Text);
            }

            if (!string.Equals(metadata.Title, "新标题", StringComparison.Ordinal)
                || !string.Equals(metadata.Theme, "dark", StringComparison.Ordinal)
                || !string.Equals(metadata.Language, "zh-CN", StringComparison.Ordinal)
                || metadata.Strict != false
                || metadata.Authors.Count != 2)
            {
                throw new InvalidOperationException("写回结果不符：" + view.Text);
            }

            foreach (var kept in new[] { "custom.dept: Dfrisc 俱乐部科技工作团", "glossary: PRT: 一种标记语言" })
            {
                if (!view.Text.Contains(kept, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("面板吃掉了它不管理的键：" + view.Text);
                }
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有回到原样：" + view.Text);
            }

            // 文档里本来没有 meta：应用时应在文首补一块（标准 9.1 要求写在文首）。
            var (plain, plainWindow) = await CreateViewAsync("# 只有正文\n");
            try
            {
                if (!plain.ApplyDocumentPropertiesForTest(
                        plain.ReadDocumentProperties() with { Title = "补上的标题" },
                        out var addReason))
                {
                    throw new InvalidOperationException("补 meta 失败：" + addReason);
                }

                await plain.ReparseAsync();
                if (!plain.Text.StartsWith("::: meta", StringComparison.Ordinal)
                    || plain.Document?.Metadata.Title != "补上的标题"
                    || plain.Document.HasErrors)
                {
                    throw new InvalidOperationException("补上的 meta 不对：" + plain.Text);
                }
            }
            finally
            {
                plainWindow.Close();
            }

            return "meta 面板改标题 / 主题 / 语言 / 严格模式，保留 custom 与术语表；缺 meta 时在文首补块；一次撤销回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.5 第 1 行：块选区 +「包裹进…」——多选连续一段包进同一容器。</summary>
    private static async Task<string> WrapSelectionAsync()
    {
        const string text = "第一段。\n\n第二段。\n\n第三段。\n\n尾段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var paragraphs = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();

            view.SelectBlockForTest(paragraphs[0]);
            view.SelectBlockForTest(paragraphs[1], add: true);

            if (!view.WrapSelectionInSnippet("sem.note", out var reason))
            {
                throw new InvalidOperationException("包裹选区失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("::: note", StringComparison.Ordinal)
                || !view.Text.Contains("第一段。", StringComparison.Ordinal)
                || !view.Text.Contains("第二段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("包裹结果不对：" + Escape(view.Text));
            }

            // 未选中的段落不该被包进去。
            var note = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SemanticBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("包裹后没有生成容器");
            var inner = note.Children.OfType<ParagraphBlock>()
                .Select(paragraph => LineTextOf(view, paragraph.Line).Trim())
                .ToList();

            if (!inner.Contains("第一段。", StringComparer.Ordinal) || !inner.Contains("第二段。", StringComparer.Ordinal))
            {
                throw new InvalidOperationException("选中的两段没有进容器：" + string.Join("、", inner));
            }

            if (inner.Contains("第三段。", StringComparer.Ordinal))
            {
                throw new InvalidOperationException("没选中的段落被一起包进去了：" + string.Join("、", inner));
            }

            if (view.Document is not { } wrapped || wrapped.HasErrors)
            {
                throw new InvalidOperationException("包裹后无法干净回读：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // 非连续选区：拒绝并说明（否则会把夹在中间的块一起包进去）。
            var fresh = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ParagraphBlock>().ToList();
            view.SelectBlockForTest(fresh[0]);
            view.SelectBlockForTest(fresh[2], add: true);

            if (view.WrapSelectionInSnippet("sem.note", out var gapReason))
            {
                throw new InvalidOperationException("非连续选区不该被包裹");
            }

            if (!gapReason.Contains("不连续", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("非连续选区的拒绝原因不明确：" + gapReason);
            }

            return "连续两段可一起包进语义框（第三段未被包入、一次撤销回原）；不连续选区被拒绝并说明";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.5 第 2 行：容器属性——标签页名与整表对齐都能写回块头行。</summary>
    private static async Task<string> ContainerPropertiesAsync()
    {
        const string text = "::: tabs\n::: tab name=\"标签一\"\n内容一。\n::: end tab\n::: end tabs\n\n"
                            + "::: table id=\"t-1\" caption=\"表题\"\n| 列一 | 列二 |\n| :-- | :-- |\n| 甲 | 乙 |\n::: end table\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var tab = document.Root.Children.OfType<LayoutBlock>().First()
                .TabItems.FirstOrDefault()
                ?? throw new InvalidOperationException("夹具缺少标签页");
            var table = document.Root.Children.OfType<TableBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("夹具缺少完整表");

            // 标签页名（§4.5：标签页名可改）。
            var tabFields = BlockPropertyCatalog.Describe(tab, hasTitleParameter: false, hasFreeText: false);
            if (!tabFields.Any(field => field.Name == "name"))
            {
                throw new InvalidOperationException("标签页的 name 字段没有出现在属性面板里");
            }

            if (!view.ApplyBlockPropertiesForTest(tab, new[] { new HeaderUpdate("name", "新标签名") }))
            {
                throw new InvalidOperationException("标签页名写回失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("name=\"新标签名\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标签页名没写回：" + Escape(view.Text));
            }

            // 整表对齐（解析器认 align=left/center/right）。
            var tableFields = BlockPropertyCatalog.Describe(table, hasTitleParameter: false, hasFreeText: false);
            if (!tableFields.Any(field => field.Name == "align"))
            {
                throw new InvalidOperationException("表格的 align 字段没有出现在属性面板里");
            }

            var tableAfter = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<TableBlock>().First();
            if (!view.ApplyBlockPropertiesForTest(tableAfter, new[] { new HeaderUpdate("align", "center") }))
            {
                throw new InvalidOperationException("整表对齐写回失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("align=\"center\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("整表对齐没写回：" + Escape(view.Text));
            }

            var reparsed = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<TableBlock>().First();
            if (reparsed.TableAlign != TableAlignment.Center)
            {
                throw new InvalidOperationException("写回后模型的整表对齐不是居中：" + reparsed.TableAlign);
            }

            if (view.Document is not { } final || final.HasErrors)
            {
                throw new InvalidOperationException("改属性后无法干净回读：" + Escape(view.Text));
            }

            return "标签页名与整表对齐都能写回块头行并干净回读（模型同步）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.5 第 4 行：章节层级——降为上一章的下一级、升到上一层，都可一步撤销。</summary>
    private static async Task<string> SectionLevelAsync()
    {
        const string text =
            "::: section id=\"s1\" title=\"第一章\"\n一章内容。\n::: end section\n\n"
            + "::: section id=\"s2\" title=\"第二章\"\n二章内容。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var sections = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SectionBlock>().ToList();

            if (!view.DemoteSection(sections[1], out var demoteReason))
            {
                throw new InvalidOperationException("章节降级失败：" + demoteReason);
            }

            await view.ReparseAsync();
            var afterDemote = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var outer = afterDemote.Root.Children.OfType<SectionBlock>().ToList();
            if (afterDemote.HasErrors || outer.Count != 1
                || !outer[0].Children.OfType<SectionBlock>().Any(child => child.Id == "s2"))
            {
                throw new InvalidOperationException("降级后第二章没有成为第一章的下一级：" + Escape(view.Text));
            }

            // 升级：把第二章重新挪出第一章。
            var nested = outer[0].Children.OfType<SectionBlock>().First(child => child.Id == "s2");
            if (!view.PromoteSection(nested, out var promoteReason))
            {
                throw new InvalidOperationException("章节升级失败：" + promoteReason);
            }

            await view.ReparseAsync();
            var afterPromote = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (afterPromote.HasErrors
                || afterPromote.Root.Children.OfType<SectionBlock>().Count() != 2)
            {
                throw new InvalidOperationException("升级后两章应回到同级：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("两次撤销应逐字回原：" + Escape(view.Text));
            }

            // 第一章（无上一个同级章节）降级：拒绝并说明。
            var first = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SectionBlock>().First();
            if (view.DemoteSection(first, out var topReason))
            {
                throw new InvalidOperationException("最前面的章节不该能降级");
            }

            if (!topReason.Contains("最前面", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("首章降级的拒绝原因不明确：" + topReason);
            }

            // 顶层章节升级：拒绝并说明。
            if (view.PromoteSection(first, out var outerReason))
            {
                throw new InvalidOperationException("顶层章节不该能升级");
            }

            if (!outerReason.Contains("最外层", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("顶层章节升级的拒绝原因不明确：" + outerReason);
            }

            return "第二章可降为第一章的下一级、再升回同级（两次撤销回原）；首章降级 / 顶层升级都拒绝并说明";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.6 / §4.7：公式块与计算块的面板带说明文案，参数可写回。</summary>
    private static async Task<string> DegradationNoteAsync()
    {
        // 计算块用 `::: func 名称(形参…)`：它是标准定义的计算区（12.1），首行又是自由文本，
        // 正好覆盖"首行参数走自由文本通道"这条写回路径。
        const string text = "::: equation id=\"eq-1\" caption=\"公式\"\nE = mc^2\n::: end equation\n\n"
                            + "::: func 三倍(x)\nMUL r0, x, 3\nRETURN r0\n::: end func\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            if (view.Document is not { } initial || initial.HasErrors)
            {
                throw new InvalidOperationException("夹具本身无法干净解析：" + Escape(view.Text));
            }
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var equation = document.Root.Children.OfType<EquationBlock>().FirstOrDefault()
                           ?? throw new InvalidOperationException("夹具缺少公式块");
            var computation = document.Root.Children.OfType<ComputationBlock>().FirstOrDefault()
                              ?? throw new InvalidOperationException("夹具缺少计算块");

            if (!view.ShowBlockProperties(equation))
            {
                throw new InvalidOperationException("公式块没有可打开的属性面板");
            }

            var equationNote = view.PropertyPanelNoteForTest;
            if (equationNote is null || !equationNote.Contains("第 13 章", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("公式面板缺少降级说明：" + (equationNote ?? "（无）"));
            }

            view.CloseBlockProperties();

            if (!view.ShowBlockProperties(computation))
            {
                throw new InvalidOperationException("计算块没有可打开的属性面板");
            }

            var computeNote = view.PropertyPanelNoteForTest;
            if (computeNote is null || !computeNote.Contains("PRTA", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("计算块面板缺少说明文案：" + (computeNote ?? "（无）"));
            }

            view.CloseBlockProperties();

            // 计算块的参数（首行冒号后的部分）由面板写回块头行。
            var computationAgain = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ComputationBlock>().First();
            var fields = BlockPropertyCatalog.Describe(computationAgain, hasTitleParameter: false, hasFreeText: false);
            if (fields.Count == 0)
            {
                throw new InvalidOperationException("计算块应当有可编辑参数（首行参数部分）");
            }

            // 该字段必须落在**自由文本**通道：计算块首行是任意表达式，不能拆成 k="v" 参数，
            // 面板也据此把它交给"整段替换类型名之后的内容"这条写回路径
            //（BlockPropertyWriter.TryReplaceHeaderBody，见 ApplyBlockProperties）。
            if (fields[0].Target != PropertyFieldTarget.FreeText)
            {
                throw new InvalidOperationException("计算块的首行参数字段应当走自由文本通道，实得 " + fields[0].Target);
            }

            if (!view.ApplyBlockPropertiesForTest(
                    computationAgain,
                    Array.Empty<HeaderUpdate>(),
                    "四倍(x)"))
            {
                throw new InvalidOperationException("计算块参数写回失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("四倍(x)", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("计算块参数没写回：" + Escape(view.Text));
            }

            if (view.Document is not { } final || final.HasErrors)
            {
                throw new InvalidOperationException("改参数后无法干净回读：" + Escape(view.Text));
            }

            return "公式 / 计算块面板都带说明文案，计算块首行参数可写回并干净回读";
        }
        finally
        {
            window.Close();
        }
    }
}
