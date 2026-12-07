using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shell;
using Perisc.Safety;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Editing;
using Prt.Core.Export;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>自检用例组：片段插入 / 包裹选区 / 选区换算 / 编辑器外壳（<see cref="SelfTest"/> 的 partial）。</summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：片段插入 / 包裹选区 / 选区换算 / 编辑器外壳。</summary>
    private static void RunEditingCases(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Editing))
        {
            return;
        }

        // 8. 右键「插入框」：每个片段在空文档中插入后都必须能被解析器接受。
        runner.Check("插入片段可解析（语义框 / 结构块 / 基础块）", () => EditingCase8());

        // 9. 包裹选区：把选中的整行内容包进语义框，原内容完整保留且结果可解析。
        runner.Check("包裹选区为语义框", () => EditingCase9());

        // 10. 文本位置换算：「选中整行」与「空白行插入 / 非空行另起一段」的边界行为。
        runner.Check("整行选区与插入落点换算", () => EditingCase10());

        // 11. 整块换算（源码栏与可视化模式共用的那一层）：
        //     缩进 / 反缩进、删除范围连同分隔换行、插入文本按容器前缀构造。
        //     这三条不经过界面，直接考纯函数——两条入口的行为因此必然一致。
        runner.Check("整块换算：缩进 / 反缩进（空行不动、行尾风格保持）", BlockEditIndentCase);
        runner.Check("整块换算：删除范围吃到一个相邻换行（首块 / 中块 / 末块）", BlockEditDeleteRangeCase);
        runner.Check("整块换算：容器内插入按前缀构造", BlockEditInsertionCase);

        // 12. 块头读取（P0.1 的映射步）：参数值区间与自由文本区间由纯函数算出，
        //     属性面板 / 章节标题 / 插图题注共用同一处，不再各扫各的。
        runner.Check("块头读取：参数值区间（引号内 / 裸值 / 子串不误命中）", BlockHeaderReaderParameterCase);
        runner.Check("块头读取：引号未闭合与自由文本的拒绝口径", BlockHeaderReaderRejectCase);

        // 13. P0.1 的**验收契约**：块头读取给出的区间，其切片必须与解析器自己解析出的值**逐字相同**。
        //     将来把这些区间改成"解析器直接产出"时，本条必须原样保持通过——它就是迁移的判据。
        runner.Check("块头读取与解析器一致（区间切片 == 解析出的参数值）", BlockHeaderMatchesParserCase);

        // 14. P0.1 收尾（解析器直接产出块头区间）：三条判据分别对应
        //     ① 区间语义（引号 / 单引号 / 裸值 / 裸标志 / 自由文本 / 引号未闭合）；
        //     ② 每个围栏块都挂上元数据（漏挂的块类型会被点名）；
        //     ③ 元数据与回退扫描结果一致（两套口径不得分叉）。
        runner.Check("块头区间元数据：解析器产出的区间与取值语义一致", BlockHeaderMetadataRangeCase);
        runner.Check("块头区间元数据：各围栏块都挂上且有 id / caption / title / cols 等参数", BlockHeaderMetadataCoverageCase);
        runner.Check("块头区间元数据与回退扫描结果一致（区间 / 标志 / 自由文本）", BlockHeaderMetadataMatchesScanCase);

        // 15. P0.2 映射层：**逐行容器前缀**由解析器记录（引用 / 嵌套引用累积），
        //     写入侧据此把跨行内容逐行补回前缀，而不是拿块自身的列号反推。
        runner.Check("逐行容器前缀：引用与嵌套引用按行记录（顶层不记）", LinePrefixTableCase);

        // 16. 映射层行内区间元数据（§5.1 第 8 条收尾）：解析器直接产出每个行内节点的
        //     `InlineSpan`（被解析文本内的偏移 / 长度）；核心契约一条：
        //     区间切片 == 解析出的令牌原文（逐类型覆盖）。
        runner.Check("行内区间：令牌区间切片与解析原文一致（16 类覆盖）", InlineSpanSlicesCase);
    }

    /// <summary>
    /// P0.2：解析器逐行记录容器前缀——引用记 <c>&gt; </c>，嵌套引用累积成 <c>&gt; &gt; </c>，
    /// 顶层行不记（没有前缀）。
    /// </summary>
    private static string LinePrefixTableCase()
    {
        const string text = "顶层段落。\n\n> 引用第一行\n> 引用第二行\n\n> > 嵌套引用\n";
        var document = PrtParser.Parse(text, new PrtOptions());

        if (document.HasErrors)
        {
            throw new InvalidOperationException("夹具解析失败：" + document.SortedDiagnostics[0].Format());
        }

        var prefixes = document.Prefixes;

        if (prefixes.HasPrefix(1) || prefixes.PrefixOf(1).Length != 0)
        {
            throw new InvalidOperationException("顶层行不该记前缀：" + prefixes.PrefixOf(1));
        }

        if (!string.Equals(prefixes.PrefixOf(3), "> ", StringComparison.Ordinal)
            || !string.Equals(prefixes.PrefixOf(4), "> ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"引用行的前缀应为 `> `：第 3 行『{prefixes.PrefixOf(3)}』第 4 行『{prefixes.PrefixOf(4)}』");
        }

        if (!string.Equals(prefixes.PrefixOf(6), "> > ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"嵌套引用应累积成 `> > `，实得『{prefixes.PrefixOf(6)}』");
        }

        if (prefixes.HasPrefix(2) || prefixes.HasPrefix(5))
        {
            throw new InvalidOperationException("空行不该记前缀");
        }

        if (prefixes.Count != 3)
        {
            throw new InvalidOperationException("记录行数不符：期望 3（两行引用 + 一行嵌套），实得 " + prefixes.Count);
        }

        return "引用两行记 `> `、嵌套引用记 `> > `、顶层与空行不记（共 3 行）";
    }

    /// <summary>
    /// §5.1 第 8 条收尾 ①：行内节点的源码区间切片必须等于解析器认定的令牌原文——
    /// 与「块头读取与解析器一致」同一条验收契约，只是作用在行内层。
    /// </summary>
    private static string InlineSpanSlicesCase()
    {
        const string text = "看 `code`、{{x}}、{键|显示}、~~删~~、H~2~、[[kbd:Ctrl+K]]、"
            + "[[ref:sec-1|概述]]、[[contents depth=2]]、[[color:red]]红[[/color]]、![图](a.png)、"
            + "[链接](https://x)、==亮==、+线+、^[注文]、x^2^、**重点**、@2026-01-01。";

        var items = InlineSourceSpans.Enumerate(text);
        var byKind = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item.Span.Slice(text) is not { } slice)
            {
                throw new InvalidOperationException($"{item.Kind} 区间越界：偏移 {item.Span.StartOffset} 长度 {item.Span.Length}（文本长 {text.Length}）");
            }

            if (!byKind.TryGetValue(item.Kind, out var slices))
            {
                byKind[item.Kind] = slices = new List<string>();
            }

            slices.Add(slice);
        }

        void Expect(string kind, params string[] expected)
        {
            if (!byKind.TryGetValue(kind, out var actual) || actual.Count != expected.Length)
            {
                var actualText = actual is null ? "（无）" : string.Join(" / ", actual);
                throw new InvalidOperationException($"{kind} 切片不符：期望 {expected.Length} 项，实得「{actualText}」");
            }

            for (var index = 0; index < expected.Length; index++)
            {
                if (!string.Equals(actual[index], expected[index], StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"{kind}[{index}] 切片『{actual[index]}』≠ 期望『{expected[index]}』");
                }
            }
        }

        Expect("CodeInline", "`code`");
        Expect("InterpolationInline", "{{x}}");
        Expect("TermLinkInline", "{键|显示}");
        Expect("StrikeInline", "~~删~~");
        Expect("SubscriptInline", "~2~");
        Expect("KbdInline", "[[kbd:Ctrl+K]]");
        Expect("RefInline", "[[ref:sec-1|概述]]");
        Expect("ContentsInline", "[[contents depth=2]]");
        Expect("ColorInline", "[[color:red]]红[[/color]]");
        Expect("LinkInline", "![图](a.png)", "[链接](https://x)");
        Expect("HighlightInline", "==亮==");
        Expect("UnderlineInline", "+线+");
        Expect("FootnoteInline", "^[注文]");
        Expect("SuperscriptInline", "^2^");
        Expect("EmphasisInline", "**重点**");
        Expect("DateLiteralInline", "@2026-01-01");

        return $"16 类 17 个节点切片逐字一致（{items.Count} 个节点，均含区间）";
    }

    /// <summary>P0.1 步骤 2 的区间样本：源码 + 要核对的参数 + 期望切片 + 期望引号判定。</summary>
    private static readonly (string Source, string Parameter, string Expected, bool Quoted)[] BlockHeaderRangeCases =
    [
        (": : : figure id=\"fig-1\" caption=\"系统 总体结构\" align=center\n![图](a.png)\n::: end figure\n", "caption", "系统 总体结构", true),
        (": : : section id=\"sec-1\" title=\"设计要点\" numeration=arabic\n正文\n::: end section\n", "title", "设计要点", true),
        // 单引号**不是**引号：单引号属于值本身（读取层与解析器都原样保留），`Quoted` 因此为假。
        (": : : figure caption='单引号题注'\n![图](a.png)\n::: end figure\n", "caption", "'单引号题注'", false),
        // 裸值取到下一个空白。
        (": : : figure align=center\n![图](a.png)\n::: end figure\n", "align", "center", false),
        (": : : columns cols=2\n正文\n::: end columns\n", "cols", "2", false),
    ];

    /// <summary>
    /// P0.1 步骤 2：解析器识别 opener 时产出的区间，其切片必须等于解析器自己认定的值。
    /// 覆盖引号值 / 单引号值 / 裸值 / 裸标志 / 自由文本 / 引号未闭合六种写法。
    /// </summary>
    private static string BlockHeaderMetadataRangeCase()
    {
        foreach (var (source, parameter, expected, quoted) in BlockHeaderRangeCases)
        {
            var text = source.Replace(": : :", ":::", StringComparison.Ordinal);
            var block = FirstFenceBlockOf(text);
            var header = block.BlockHeader
                         ?? throw new InvalidOperationException("该块没有块头区间元数据：" + parameter);
            var found = header.Find(parameter)
                        ?? throw new InvalidOperationException(
                            $"元数据里没有参数 `{parameter}`：{SourceLineOf(text, block.Line)}");

            var sliced = SourceLineOf(text, block.Line).Substring(found.ValueStart, found.ValueLength);
            if (!string.Equals(sliced, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"区间切片『{sliced}』≠ 解析器的取值『{expected}』");
            }

            if (found.Quoted != quoted)
            {
                throw new InvalidOperationException($"`{parameter}` 的引号判定不符：{found.Quoted}");
            }
        }

        // 裸标志：参数在，但没有取值区间（`toc` 不是 `=` 参数）。
        const string flagText = "::: figure id=\"fig-1\" toc\n![图](a.png)\n::: end figure\n";
        var flagHeader = FirstFenceBlockOf(flagText).BlockHeader!;
        if (flagHeader.Find("toc") is not { IsFlag: true, HasValue: false })
        {
            throw new InvalidOperationException("裸标志 `toc` 应记成「没有取值的标志参数」");
        }

        // `id=` 前面必须是空白：`fig-1` 里的 `id` 不能命中（元数据按 token 切，天然不会）。
        if (flagHeader.Find("id") is not { ValueLength: > 0 } id
            || !string.Equals(SourceLineOf(flagText, 1).Substring(id.ValueStart, id.ValueLength), "fig-1", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("`id` 参数定位错误（可能命中了别的值的子串）");
        }

        // 自由文本（`::: section 我的标题`）：与解析出的章节标题一字不差。
        const string freeText = "::: section 我的标题\n正文\n::: end section\n";
        var freeHeader = FirstFenceBlockOf(freeText).BlockHeader!;
        if (freeHeader.FreeText is not { IsFreeText: true } free
            || !string.Equals(SourceLineOf(freeText, 1).Substring(free.ValueStart, free.ValueLength), "我的标题", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("自由文本区间与解析出的标题不一致");
        }

        // 引号未闭合：参数在（解析器取到行尾当值），但位置**不猜**。
        const string unterminated = "::: figure caption=\"未闭合\n![图](a.png)\n::: end figure\n";
        if (FirstFenceBlockOf(unterminated).BlockHeader!.Find("caption") is not { IsUnterminated: true, HasValue: false })
        {
            throw new InvalidOperationException("引号未闭合时应记成 `IsUnterminated` 且没有可定位的取值");
        }

        return "引号值 / 单引号值 / 裸值 / 裸标志 / 自由文本 / 引号未闭合六种写法均与解析器一致";
    }

    /// <summary>
    /// P0.1 步骤 3 的覆盖夹具：每个围栏块类型各一个。
    /// <para>
    /// 注意 `::: meta` 用 `::: end meta` 收尾：裸 `:::` 对 meta 是"可选分隔行"，会把后面的块整段吞进 meta 块体
    /// （写这段夹具时踩过一次，表现为"夹具缺少块类型 SemanticBlock"）。
    /// </para>
    /// </summary>
    private const string BlockHeaderCoverageFixture = """
        ::: meta
        title: 块头元数据
        ::: end meta

        ::: note 提示标题
        提示内容。
        ::: end note

        ::: summary
        摘要内容。
        ::: end summary

        ::: section id="sec-1" title="章节标题" numeration=arabic toc
        章节正文。
        ::: end section

        ::: figure id="fig-1" caption="插图题注"
        ![图](a.png)
        ::: end figure

        ::: equation id="eq-1" caption="公式题注"
        a^2 + b^2 = c^2
        ::: end equation

        ::: table id="tbl-1" caption="表格题注" align=center
        | 甲 | 乙 |
        | --- | --- |
        | 1 | 2 |
        ::: end table

        ::: columns cols=2
        ::: column
        左栏。
        ::: end column
        ::: column
        右栏。
        ::: end column
        ::: end columns

        ::: tabs
        ::: tab name="第一页"
        页一。
        ::: end tab
        ::: end tabs

        ::: collapse title="折叠标题" default-open
        折叠内容。
        ::: end collapse

        ::: text color=red size=large align=center bold
        样式内容。
        ::: end text

        ::: align center
        对齐内容。
        ::: end align

        ::: theme name="自定义" base=default
        color: red
        ::: end theme

        ::: refs
        设计 = sec-1 | 章节标题
        ::: end refs

        ::: code lang=csharp
        var x = 1;
        ::: end code

        ::: run
        print(1);
        ::: end run

        ::: mystery 未知块
        原样保留。
        ::: end mystery
        """;

    /// <summary>P0.1 步骤 3 要求能取到的参数（逐块类型点名用）。</summary>
    private static readonly (string Name, string? Expected)[] BlockHeaderRequiredParameters =
    [
        ("id", "sec-1"),
        ("caption", "插图题注"),
        ("title", "章节标题"),
        ("cols", "2"),
        ("default-open", null),     // 裸标志：只要求"参数在"
        ("name", "第一页"),
    ];

    /// <summary>P0.1 步骤 3 覆盖到的围栏块类型（缺哪个会被点名）。</summary>
    private static readonly Type[] BlockHeaderCoveredTypes =
    [
        typeof(MetaBlock), typeof(SectionBlock), typeof(FigureBlock), typeof(EquationBlock),
        typeof(TableBlock), typeof(SemanticBlock), typeof(SummaryBlock), typeof(TextStyleBlock),
        typeof(AlignBlock), typeof(ThemeBlock), typeof(RefsBlock), typeof(CodeBlock),
        typeof(ComputationBlock), typeof(UnknownBlock), typeof(LayoutBlock), typeof(TabBlock),
    ];

    /// <summary>
    /// P0.1 步骤 3：**每个**围栏块都必须带上块头区间（`:::` 起始行却没有元数据的块会被点名），
    /// 并且常用参数（`id` / `caption` / `title` / `cols` / `default-open` / `name`）都能取到。
    /// </summary>
    private static string BlockHeaderMetadataCoverageCase()
    {
        const string text = BlockHeaderCoverageFixture;
        var document = PrtParser.Parse(text, new PrtOptions { Strict = false });
        var covered = new List<string>();

        foreach (var block in FlattenBlocks(document.Root))
        {
            if (block is DocumentBlock)
            {
                continue;   // 文档根节点没有自己的源码行（Line 只是默认值 1）
            }

            var raw = SourceLineOf(text, block.Line);
            if (!raw.TrimStart().StartsWith(":::", StringComparison.Ordinal))
            {
                continue;   // 不是围栏块（段落 / 标题 / 列表项 / 管道表…本就没有块头）
            }

            var header = block.BlockHeader
                         ?? throw new InvalidOperationException(
                             $"块「{block.GetType().Name}」的起始行是块头行，却没有区间元数据：" +
                             $"第 {block.Line} 行「{raw.TrimStart()}」");

            if (header.Line != block.Line)
            {
                throw new InvalidOperationException(
                    $"块「{block.GetType().Name}」的元数据行号不符：{header.Line} ≠ {block.Line}");
            }

            // 标准形态（`:::` 起头的行）必须"下标与本行文本对得上"——对得上，读取侧就会用元数据
            // 而不是回退扫描。这条断言就是"元数据已是唯一真相"在标准形态上的判据（见 P0.1 §六 判据 3）。
            if (!header.Matches(raw))
            {
                throw new InvalidOperationException(
                    $"块「{block.GetType().Name}」的元数据下标与本行文本对不上（会改错位置）：第 {block.Line} 行");
            }

            covered.Add(block.GetType().Name);
        }

        var blocks = new List<PrtBlock>(FlattenBlocks(document.Root));
        foreach (var (name, expected) in BlockHeaderRequiredParameters)
        {
            RequireParameter(blocks, text, name, expected);
        }

        foreach (var required in BlockHeaderCoveredTypes)
        {
            if (blocks.TrueForAll(block => block.GetType() != required))
            {
                throw new InvalidOperationException("夹具缺少块类型：" + required.Name);
            }
        }

        if (document.Root.Children.Count == 0 || covered.Count < 15)
        {
            throw new InvalidOperationException($"夹具覆盖不足：只覆盖了 {covered.Count} 个围栏块");
        }

        return $"{covered.Count} 个围栏块全部带上块头区间；id / caption / title / cols / default-open / name 均可取到";
    }

    /// <summary>P0.1 步骤 4 的对照样本：各种真实块头写法（`:::` 收尾使其各自成块）。</summary>
    private static readonly string[] BlockHeaderSampleLines =
    [
        "::: figure id=\"fig-1\" caption=\"系统 总体结构\" align=center toc",
        "::: figure id=\"fig-1\" caption='单引号题注'",
        "::: section id=\"sec-1\" title=\"设计要点\" numeration=arabic toc",
        "::: section 我的标题",
        "::: table id=\"tbl-1\" caption=\"题注\" align=center",
        "::: collapse title=\"折叠\" default-open=false",
        "::: columns cols=2",
        "::: tab name=\"第一页\"",
        "::: equation id=\"eq-1\" caption=\"公式\"",
    ];

    /// <summary>
    /// P0.1 步骤 4：「解析器产出的区间」与「读取侧的回退扫描」必须给出**同一结果**——
    /// 参数值区间、引号判定、裸标志（无值）、自由文本区间，逐项对照；另钉两处边界（见
    /// <see cref="AssertBlockHeaderBoundaries"/>）。
    /// </summary>
    private static string BlockHeaderMetadataMatchesScanCase()
    {
        var compared = CompareMetadataWithScan();
        AssertBlockHeaderBoundaries();

        return $"{BlockHeaderSampleLines.Length} 种块头写法的元数据与回退扫描逐项一致（共对照 {compared} 处参数）；"
             + "容器前缀行按旧口径回退、非法名后的 caption= 两条路径都拒绝";
    }

    /// <summary>把每种块头写法的每个参数在"元数据"与"回退扫描"两侧对照一遍，返回对照的参数处数。</summary>
    private static int CompareMetadataWithScan()
    {
        var compared = 0;

        foreach (var header in BlockHeaderSampleLines)
        {
            var block = FirstFenceBlockOf(header + "\n:::\n");
            var span = block.BlockHeader
                       ?? throw new InvalidOperationException("该块没有块头区间元数据：" + header);

            foreach (var parameter in span.Parameters)
            {
                var scanFound = BlockHeaderReader.TryGetParameterValueRange(
                    header, parameter.Name, out var start, out var length, out var quoted);

                if (parameter.HasValue)
                {
                    // 元数据说"有值" → 回退扫描必须给出同一区间与同一引号判定。
                    if (!scanFound
                        || start != parameter.ValueStart
                        || length != parameter.ValueLength
                        || quoted != parameter.Quoted)
                    {
                        throw new InvalidOperationException(
                            $"元数据与回退扫描不一致：`{header}` 的 `{parameter.Name}`" +
                            $"（元数据 [{parameter.ValueStart},{parameter.ValueLength}) 引号={parameter.Quoted}；" +
                            $"扫描 [{start},{length}) 引号={quoted} 命中={scanFound}）");
                    }
                }
                else if (scanFound)
                {
                    // 元数据说"没有可定位的取值"（裸标志 / 引号未闭合）→ 扫描也必须拒绝。
                    throw new InvalidOperationException(
                        $"元数据认为 `{parameter.Name}` 没有可定位取值，回退扫描却给出了区间：{header}");
                }

                compared++;
            }

            // 自由文本：两条路径要么都拒绝，要么给出同一区间。
            var scanFree = BlockHeaderReader.TryGetFreeTextRange(header, out var freeStart, out var freeLength);
            var metadataFree = span.FreeText is { ValueLength: > 0 };
            if (scanFree != metadataFree
                || (metadataFree
                    && (freeStart != span.FreeText!.ValueStart || freeLength != span.FreeText.ValueLength)))
            {
                throw new InvalidOperationException("自由文本区间不一致：" + header);
            }
        }

        return compared;
    }

    /// <summary>
    /// P0.1 步骤 4 的两处边界：① 带容器前缀的块头行必须回退（元数据下标与原始行不同源，
    /// 直接用就会改错位置）；② 非法名之后的 `caption=` 不得被读取层"找到"（那是与解析器分叉的老毛病）。
    /// </summary>
    private static void AssertBlockHeaderBoundaries()
    {
        // 带容器前缀的块头行（`> ::: figure caption="甲"`）：解析器看到的是**去掉前缀后**的子文本，
        // 元数据的行内下标与原始行错开若干字符。`Matches` 必须拒绝它（否则就会改错位置），
        // 而"就在这一行里找"的回退扫描仍要给出正确的取值区间——P0.2 提供逐行前缀区间之前，
        // 容器内块头是回退路径唯一还被需要的地方（也是"回退可以整体删除"这条严格读法的边界）。
        const string nested = "> ::: figure caption=\"甲\"";
        var nestedBlock = FirstFenceBlockOf(nested + "\n> ![图](a.png)\n> ::: end figure\n");
        if (nestedBlock.BlockHeader!.Matches(nested))
        {
            throw new InvalidOperationException("带容器前缀的行不该被认为与元数据同源（下标已错开）");
        }

        if (!BlockHeaderReader.TryGetParameterValueRange(nested, "caption", out var nestedStart, out var nestedLength, out _)
            || !string.Equals(nested.Substring(nestedStart, nestedLength), "甲", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("容器内块头行的回退扫描没能定位到参数值");
        }

        // 这条是"两处独立实现迟早分叉"的实例，也是本步要消掉的错位：
        // `::: figure 图注文字 caption="x"` —— 解析器遇到非法名（中文）就把余下全部当自由文本，
        // `caption` 因此**不是**参数。旧的反扫实现能"找到"它（于是把改写写进一处解析器根本不看的值），
        // 现在读取层与解析器共用同一份扫描：两条路径都必须说"没有这个参数"。
        const string trap = "::: figure 图注文字 caption=\"x\"";
        var trapBlock = FirstFenceBlockOf(trap + "\n![图](a.png)\n::: end figure\n");
        if (trapBlock.BlockHeader!.Find("caption") is not null)
        {
            throw new InvalidOperationException("非法名之后的 `caption=` 不应被记成参数（解析器不认它）");
        }

        if (BlockHeaderReader.TryGetParameterValueRange(trap, "caption", out _, out _, out _))
        {
            throw new InvalidOperationException("读取层不该「找到」解析器不认的 caption= 参数（错位的老毛病）");
        }
    }

    /// <summary>取文本中第 <paramref name="lineNumber"/> 行（1 基）的原文。</summary>
    private static string SourceLineOf(string text, int lineNumber)
    {
        var lines = text.Split('\n');
        return lineNumber >= 1 && lineNumber <= lines.Length ? lines[lineNumber - 1] : string.Empty;
    }

    /// <summary>解析一段文本，取第一个带块头区间元数据的块（夹具里即首个围栏块）。</summary>
    private static PrtBlock FirstFenceBlockOf(string text)
    {
        var document = PrtParser.Parse(text, new PrtOptions { Strict = false });
        foreach (var block in FlattenBlocks(document.Root))
        {
            if (block.BlockHeader is not null)
            {
                return block;
            }
        }

        throw new InvalidOperationException("夹具里没有带块头区间元数据的块");
    }

    /// <summary>按文档顺序深度优先枚举块树（自检用；Prt.Core 的遍历工具是 internal）。</summary>
    private static IEnumerable<PrtBlock> FlattenBlocks(PrtBlock root)
    {
        yield return root;

        foreach (var child in ChildrenOf(root))
        {
            foreach (var descendant in FlattenBlocks(child))
            {
                yield return descendant;
            }
        }

        // 分栏 / 标签页的子块挂在 ColumnItems / TabItems 上，列表条目挂在 Items 上——
        // 这三处不在 Children 里，不补上就会"看不见"里面的块。
        switch (root)
        {
            case LayoutBlock layout:
                foreach (var column in layout.ColumnItems)
                {
                    foreach (var descendant in FlattenBlocks(column))
                    {
                        yield return descendant;
                    }
                }
                foreach (var tab in layout.TabItems)
                {
                    foreach (var descendant in FlattenBlocks(tab))
                    {
                        yield return descendant;
                    }
                }
                break;

            case ListBlock list:
                foreach (var item in list.Items)
                {
                    foreach (var descendant in FlattenBlocks(item))
                    {
                        yield return descendant;
                    }
                }
                break;
        }
    }

    /// <summary>断言某个参数确实出现在某个块的块头元数据里（并可核对切片）。</summary>
    private static void RequireParameter(
        IReadOnlyList<PrtBlock> blocks,
        string text,
        string name = "id",
        string? expected = null)
    {
        foreach (var block in blocks)
        {
            if (block.BlockHeader?.Find(name) is not { } parameter)
            {
                continue;
            }

            if (expected is null)
            {
                return;   // 只要求"参数在"（裸标志没有取值）
            }

            var sliced = SourceLineOf(text, block.Line).Substring(parameter.ValueStart, parameter.ValueLength);
            if (string.Equals(sliced, expected, StringComparison.Ordinal))
            {
                return;
            }
        }

        throw new InvalidOperationException(
            expected is null ? $"没有任何块头的元数据里带参数 `{name}`" : $"没有任何块头的 `{name}` 等于『{expected}』");
    }

    /// <summary>
    /// 块头映射的验收契约：对若干真实块头写法，
    /// 「按 BlockHeaderReader 拿到的区间切出来的文本」必须等于「解析器给出的参数值」。
    /// </summary>
    private static string BlockHeaderMatchesParserCase()
    {
        (string Source, string? Parameter, string Expected)[] cases =
        [
            (": : : figure id=\"fig-x\" caption=\"系统 总体结构\"\n![图](a.png)\n::: end figure\n", "caption", "系统 总体结构"),
            (": : : section title=\"设计要点\"\n正文\n::: end section\n", "title", "设计要点"),
            // 单引号**不是**引号（只有 `"` 是）：单引号属于值本身，读取层与解析器都必须原样保留。
            (": : : figure id=\"fig-1\" caption='单引号题注' toc\n![图](a.png)\n::: end figure\n", "caption", "'单引号题注'"),
        ];

        foreach (var (source, parameter, expected) in cases)
        {
            // 夹具首行写成 ": : :" 只为避免源码里出现连续冒号被误读；这里还原成真写法。
            var text = source.Replace(": : :", ":::", StringComparison.Ordinal);
            var document = PrtParser.Parse(text, new PrtOptions());
            if (document.HasErrors)
            {
                throw new InvalidOperationException("夹具解析失败：" + document.SortedDiagnostics[0].Format());
            }

            var headerLine = text.Split('\n')[0];
            if (!BlockHeaderReader.TryGetParameterValueRange(headerLine, parameter!, out var start, out var length, out _))
            {
                throw new InvalidOperationException($"未能定位参数 `{parameter}=`：{headerLine}");
            }

            var sliced = headerLine.Substring(start, length);
            if (!string.Equals(sliced, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"区间切片与期望值不一致：『{sliced}』≠『{expected}』");
            }

            // 解析器侧的值（章节标题 / 插图题注都直接来自块头）必须与切片一致。
            var actual = document.Root.Children.Count > 0
                ? document.Root.Children[0] switch
                {
                    SectionBlock section => section.Title,
                    FigureBlock figure => figure.Caption,
                    _ => expected,
                }
                : expected;

            if (!string.Equals(actual, sliced, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"解析器值『{actual}』与区间切片『{sliced}』不一致（{headerLine}）");
            }
        }

        // 自由文本形式（`::: section 我的标题`）同样必须与解析器的标题一致。
        const string freeText = "::: section 我的标题\n正文\n::: end section\n";
        var freeDocument = PrtParser.Parse(freeText, new PrtOptions());
        var freeLine = freeText.Split('\n')[0];
        var sectionBlock = freeDocument.Root.Children.OfType<SectionBlock>().FirstOrDefault()
            ?? throw new InvalidOperationException("夹具未生成章节块");
        if (!BlockHeaderReader.TryGetFreeTextRange(freeLine, out var freeStart, out var freeLength)
            || !string.Equals(freeLine.Substring(freeStart, freeLength), sectionBlock.Title, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("自由文本区间与解析出的标题不一致");
        }

        return "引号值 / 单引号值 / 自由文本三种写法的区间切片均与解析器值逐字一致";
    }

    /// <summary>块头参数值区间：引号内、裸值、以及"不能命中别的值的子串"。</summary>
    private static string BlockHeaderReaderParameterCase()
    {
        const string line = "::: figure id=\"fig-1\" caption=\"系统总体结构\" align=center toc";

        if (!BlockHeaderReader.TryGetParameterValueRange(line, "caption", out var start, out var length, out var quoted)
            || !quoted
            || line.Substring(start, length) != "系统总体结构")
        {
            throw new InvalidOperationException("caption 引号值区间定位错误");
        }

        if (!BlockHeaderReader.TryGetParameterValueRange(line, "align", out start, out length, out quoted)
            || quoted
            || line.Substring(start, length) != "center")
        {
            throw new InvalidOperationException("align 裸值区间定位错误");
        }

        // `id=` 前面必须是空白：`fig-1` 里的 `id` 不能命中。
        if (!BlockHeaderReader.TryGetParameterValueRange(line, "id", out start, out length, out _)
            || line.Substring(start, length) != "fig-1")
        {
            throw new InvalidOperationException("id 参数定位错误（可能命中了别的值的子串）");
        }

        if (BlockHeaderReader.TryGetParameterValueRange(line, "toc", out _, out _, out _))
        {
            throw new InvalidOperationException("裸标志 `toc` 没有值，不应给出值区间");
        }

        return "引号值 / 裸值 / 子串不误命中 / 裸标志无值区间均正确";
    }

    /// <summary>引号未闭合不猜位置；自由文本与参数区分的拒绝口径。</summary>
    private static string BlockHeaderReaderRejectCase()
    {
        if (BlockHeaderReader.TryGetParameterValueRange("::: figure caption=\"未闭合", "caption", out _, out _, out _))
        {
            throw new InvalidOperationException("引号未闭合时不应给出值区间");
        }

        if (!BlockHeaderReader.TryGetFreeTextRange("::: section 设计要点", out var start, out var length)
            || !"::: section 设计要点".Substring(start, length).Equals("设计要点", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("自由文本区间定位错误");
        }

        if (BlockHeaderReader.TryGetFreeTextRange("::: section title=\"甲\"", out _, out _))
        {
            throw new InvalidOperationException("含 `=` 时是参数区，不应当成自由文本");
        }

        if (BlockHeaderReader.TryGetFreeTextRange("::: section", out _, out _))
        {
            throw new InvalidOperationException("没有自由文本时不应给出区间");
        }

        return "引号未闭合拒绝、自由文本可取、含 `=` 与空自由文本拒绝";
    }

    /// <summary>整块缩进 / 反缩进：非空行加 / 去两个空格，空行与行尾风格保持原样。</summary>
    private static string BlockEditIndentCase()
    {
        const string source = "| 甲 | 乙 |\r\n| :-- | --: |\r\n\r\n| 1 | 2 |";

        var deeper = BlockEdit.Indent(source, deeper: true);
        if (!deeper.StartsWith("  | 甲 | 乙 |\r\n", StringComparison.Ordinal)
            || !deeper.Contains("\r\n\r\n", StringComparison.Ordinal)
            || !deeper.EndsWith("  | 1 | 2 |", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("缩进结果不符（应每非空行加两个空格、空行不动、CRLF 保持）："
                + deeper.Replace("\r", "\\r", StringComparison.Ordinal));
        }

        var shallower = BlockEdit.Indent(deeper, deeper: false);
        if (!string.Equals(shallower, source, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("反缩进应逐字回到原状："
                + shallower.Replace("\r", "\\r", StringComparison.Ordinal));
        }

        // 无缩进时反缩进是恒等变换（不能把行首的空格当成段落内容吃掉）。
        if (!string.Equals(BlockEdit.Indent("甲", deeper: false), "甲", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("无缩进时反缩进应保持原样");
        }

        return "缩进 / 反缩进可逆，空行与 CRLF 均保持原样";
    }

    /// <summary>删除范围：吃掉块自身的行尾与紧随的分隔空行；末块改为吃前置换行；不能越界。</summary>
    private static string BlockEditDeleteRangeCase()
    {
        const string text = "甲\r\n\r\n乙\r\n\r\n丙";

        // 中块：连它后面那个分隔空行一起删 → 只剩一条空行分隔。
        var middle = BlockEdit.WidenDeleteRange(text, 5, 6);
        if (middle != (5, 10))
        {
            throw new InvalidOperationException($"中块删除范围应为 [5,10)，实得 [{middle.Start},{middle.End})");
        }

        if (text.Remove(middle.Start, middle.End - middle.Start) != "甲\r\n\r\n丙")
        {
            throw new InvalidOperationException("中块删除后应只剩一个空行分隔");
        }

        // 首块：连它后面的分隔空行一起删 → 文档不以空行开头。
        var first = BlockEdit.WidenDeleteRange(text, 0, 1);
        if (first != (0, 5) || text.Remove(first.Start, first.End - first.Start) != "乙\r\n\r\n丙")
        {
            throw new InvalidOperationException($"首块删除范围应为 [0,5)，实得 [{first.Start},{first.End})");
        }

        // 末块（后面没有换行）：吃前面的一个换行，文件仍以换行结尾。
        var last = BlockEdit.WidenDeleteRange(text, 10, 11);
        if (last != (8, 11) || text.Remove(last.Start, last.End - last.Start) != "甲\r\n\r\n乙\r\n")
        {
            throw new InvalidOperationException($"末块删除范围应为 [8,11)，实得 [{last.Start},{last.End})");
        }

        // 挨着的两块之间只有一个换行（列表条目）：只吃一个，不能把下一块也吞掉。
        const string tight = "- 甲\n- 乙";
        var tightRange = BlockEdit.WidenDeleteRange(tight, 0, 3);
        if (tightRange != (0, 4) || tight.Remove(tightRange.Start, tightRange.End - tightRange.Start) != "- 乙")
        {
            throw new InvalidOperationException($"紧邻块删除范围应为 [0,4)，实得 [{tightRange.Start},{tightRange.End})");
        }

        return "中块 / 首块连分隔空行吃掉、末块吃前置换行、紧邻块只吃一个换行";
    }

    /// <summary>插入文本：空行分隔 + 容器前缀 + 正文（多余尾随换行被去掉）。</summary>
    private static string BlockEditInsertionCase()
    {
        var plain = BlockEdit.BuildInsertion("新段落", "\r\n", string.Empty);
        if (plain != "\r\n\r\n新段落")
        {
            throw new InvalidOperationException("顶层插入应为「空行 + 正文」，实得："
                + plain.Replace("\r", "\\r", StringComparison.Ordinal));
        }

        var inContainer = BlockEdit.BuildInsertion("新段落\n", "\n", "> ");
        if (inContainer != "\n\n> 新段落")
        {
            throw new InvalidOperationException("容器内插入应带逐行前缀且去掉尾随换行，实得："
                + inContainer.Replace("\n", "\\n", StringComparison.Ordinal));
        }

        return "顶层 / 容器内插入文本构造正确（前缀保留、尾随换行去掉）";
    }

    /// <summary>用例 8：插入片段可解析（语义框 / 结构块 / 基础块）</summary>
    private static string EditingCase8()
    {
            var inserted = 0;
            foreach (var snippet in PrtSnippets.All)
            {
                var edit = PrtSnippets.InsertSnippet(string.Empty, 0, snippet);
                var document = PrtParser.Parse(edit.Text, new PrtOptions());
                if (document.HasErrors)
                {
                    var first = document.SortedDiagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
                    throw new InvalidOperationException($"{snippet.Label}（{snippet.Id}）插入结果无法解析：{first.Format()}");
                }

                if (edit.SelectionStart < 0 || edit.SelectionStart > edit.Text.Length)
                {
                    throw new InvalidOperationException($"{snippet.Label}：编辑后选区越界");
                }

                inserted++;
            }

            return $"{inserted} 个片段插入后均无解析错误（语义框 {PrtSnippets.InGroup(PrtSnippets.GroupSemantic).Count} · " +
                   $"结构块 {PrtSnippets.InGroup(PrtSnippets.GroupStructure).Count} · " +
                   $"基础块 {PrtSnippets.InGroup(PrtSnippets.GroupBasic).Count} · " +
                   $"行内格式 {PrtSnippets.InGroup(PrtSnippets.GroupInline).Count} · " +
                   $"计算与指令 {PrtSnippets.InGroup(PrtSnippets.GroupCompute).Count}）";
    }

    /// <summary>用例 9：包裹选区为语义框</summary>
    private static string EditingCase9()
    {
            const string source = "第一行内容\r\n第二行内容\r\n\r\n后续段落";
            var snippet = PrtSnippets.ById("sem.warning")
                          ?? throw new InvalidOperationException("缺少语义框片段");
            var edit = PrtSnippets.WrapSelection(source, 0, 12, snippet);
            var document = PrtParser.Parse(edit.Text, new PrtOptions());

            if (document.HasErrors)
            {
                throw new InvalidOperationException("包裹结果无法解析：" + document.SortedDiagnostics[0].Format());
            }

            var warning = FindSemantic(document.Root.Children, SemanticKind.Warning)
                          ?? throw new InvalidOperationException("未生成 warning 语义块");
            if (warning.Children.Count == 0)
            {
                throw new InvalidOperationException("语义块内未保留原文内容");
            }

            if (!edit.Text.Contains("第一行内容", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("原文内容丢失");
            }

            return $"警告框包裹 {warning.Children.Count} 个块，编辑后选中 {edit.SelectionLength} 字符";
    }

    /// <summary>用例 10：整行选区与插入落点换算</summary>
    private static string EditingCase10()
    {
            const string text = "第一行\r\n第二行\r\n\r\n第四行";

            var (lineStart, lineLength) = PrtSnippets.WholeLineRange(text, 2);
            var line = text.Substring(lineStart, lineLength);
            if (line != "第一行\r\n")
            {
                throw new InvalidOperationException($"「选中整行」结果错误：{line.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}");
            }

            var expanded = PrtSnippets.ExpandToWholeLines(text, 1, 2);
            if (expanded.Start != 0 || expanded.Length != lineLength - 2)
            {
                throw new InvalidOperationException($"选区扩张结果错误：[{expanded.Start},{expanded.Length})");
            }

            var snippet = PrtSnippets.ById("sem.note")
                          ?? throw new InvalidOperationException("缺少语义框片段");

            // 非空行中间插入 → 必须另起一段，围栏不能并进原行。
            var midApplied = ApplyEdit(text, PrtSnippets.InsertSnippet(text, 2, snippet));
            if (!midApplied.Contains("第一行\r\n::: note\r\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("非空行插入未另起一段：" + midApplied.Replace("\r", "\\r", StringComparison.Ordinal));
            }

            // 空白行插入 → 直接占用该行。
            var blankIndex = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 2;
            var blankApplied = ApplyEdit(text, PrtSnippets.InsertSnippet(text, blankIndex, snippet));
            if (!blankApplied.Contains("第二行\r\n::: note\r\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("空白行插入落点错误：" + blankApplied.Replace("\r", "\\r", StringComparison.Ordinal));
            }

            if (PrtParser.Parse(blankApplied, new PrtOptions()).HasErrors)
            {
                throw new InvalidOperationException("空白行插入后解析失败：" + blankApplied.Replace("\r", "\\r", StringComparison.Ordinal));
            }

            return "整行含换行、选区扩张到行首、非空行另起段、空白行就地占用均正确";
    }
}
