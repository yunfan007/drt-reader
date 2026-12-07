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
