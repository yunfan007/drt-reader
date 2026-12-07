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
}
