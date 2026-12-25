using Prt.App.Rendering;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Rendering;
using Prt.Core.Storage;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>自检用例组：标准符合性（<see cref="SelfTest"/> 的 partial）。</summary>
/// <remarks>
/// 每一条都对着标准正文的一节写，而不是对着实现写：
/// 5.1（NFC）、21.4.2（首个致命错误即终止）、21.4.5（警告代码以 W_ 开头）。
/// </remarks>
internal static partial class SelfTest
{
    private static void RunStandardsCases(CaseRunner runner)
    {
        if (!runner.BeginGroup(GroupNames.Standards))
        {
            return;
        }

        runner.Check("5.1：解析前做 NFC 规范化", () => StandardsCase1());
        runner.Check("21.4.2：严格模式只报首个致命错误", () => StandardsCase2());
        runner.Check("21.4.2：宽松模式继续收集后续错误", () => StandardsCase3());
        runner.Check("21.4.5：警告代码以 W_ 开头", () => StandardsCase4());
        runner.Check("8.4：chart 声明式数据解析为图表块", () => StandardsCase5());
        runner.Check("8.4：行内公式解析为 MathInline", () => StandardsCase6());
        runner.Check("8.6：附件区逐字节解析并按声明长度读出", () => StandardsCase7());
        runner.Check("8.4：LaTeX 最小子集可排版（分式 / 根式 / 希腊字母）", () => StandardsCase8());
        runner.Check("8.4：chart 块在预览中画出坐标轴与数据", () => StandardsCase9());
        runner.Check("8.4：虚拟预览也真实呈现 chart / equation / 行内公式", () => StandardsCase10());
        runner.Check("8.6：附件区追加保留旧字节并拒绝非法文件名", () => StandardsCase11());
        runner.Check("8.4：LaTeX 扩展命令（二项式 / 重音 / 关系符 / array）", () => StandardsCase12());
    }

    /// <summary>用例 1：组合序列与预制字符在解析入口合并为同一码点序列。</summary>
    private static string StandardsCase1()
    {
        var composed = PrtParser.Parse("e\u0301");
        if (!string.Equals(composed.Source.Text, "\u00e9", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"组合序列未规范化为预制字符：长度 {composed.Source.Text.Length}，首码点 U+{(int)composed.Source.Text[0]:X4}");
        }

        // 已经预制的字符不得被改成别的形态（规范化是幂等的）。
        var precomposed = PrtParser.Parse("\u00e9");
        if (!string.Equals(precomposed.Source.Text, "\u00e9", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("预制字符被改写");
        }

        return "e+U+0301 → U+00E9；预制字符不变";
    }

    /// <summary>用例 2：前一处语法错误之后的内容不再解析，错误数恒为 1。</summary>
    private static string StandardsCase2()
    {
        const string text = "::: nosuchblock\n正文\n:::\n\n::: othernope\n正文\n:::\n";
        var document = PrtParser.Parse(text, new PrtOptions { Strict = true });
        var errors = document.Diagnostics.ErrorCount;
        if (errors != 1)
        {
            var codes = string.Join(",", document.Diagnostics.Select(d => d.Code));
            throw new InvalidOperationException($"严格模式应只报 1 处致命错误，实际 {errors} 处：{codes}");
        }

        return "首个错误后停止，错误数 = 1";
    }

    /// <summary>用例 3：同一份文本在宽松模式下继续解析，能看到后续错误。</summary>
    private static string StandardsCase3()
    {
        const string text = "::: nosuchblock\n正文\n:::\n\n::: othernope\n正文\n:::\n";
        var document = PrtParser.Parse(text, new PrtOptions { Strict = false });
        // 宽松模式下同一批问题降级为警告（W_ 形态），因此不能按 ErrorCount 断言；
        // 这里验的是"没有在首个问题处停住"：至少能看到两处诊断。
        if (document.Diagnostics.Items.Count < 2)
        {
            throw new InvalidOperationException($"宽松模式应继续收集诊断，实际 {document.Diagnostics.Items.Count} 处");
        }

        return $"继续收集，诊断数 = {document.Diagnostics.Items.Count}";
    }

    /// <summary>用例 4：历史 PRT00xx 警告在展示层映射为 W_ 形态；错误码保持原样。</summary>
    private static string StandardsCase4()
    {
        var format = new Diagnostic(DiagnosticSeverity.Warning, PrtDiagnosticCodes.ChineseFormatError, "中英文间缺空格", 2, 1);
        if (format.DisplayCode != "W_FORMAT")
        {
            throw new InvalidOperationException($"中文格式警告应为 W_FORMAT，实际 {format.DisplayCode}");
        }

        var degrade = new Diagnostic(DiagnosticSeverity.Warning, PrtDiagnosticCodes.ComputationNotSupported, "已降级", 1, 1);
        if (degrade.DisplayCode != "W_DEGRADE")
        {
            throw new InvalidOperationException($"降级警告应为 W_DEGRADE，实际 {degrade.DisplayCode}");
        }

        var error = new Diagnostic(DiagnosticSeverity.Error, PrtDiagnosticCodes.UnclosedFence, "未闭合", 1, 1);
        if (error.DisplayCode != "PRT0001")
        {
            throw new InvalidOperationException($"错误码不应被改写，实际 {error.DisplayCode}");
        }

        if (!format.ToStandardText("a.drt").Contains(" 警告 W_FORMAT: ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("单行诊断未使用 W_ 代码：" + format.ToStandardText("a.drt"));
        }

        return "W_FORMAT / W_DEGRADE；错误码不变";
    }

    /// <summary>用例 5：chart 块头与数据行成立时解析为 <see cref="ChartBlock"/>，系列与数值齐全。</summary>
    private static string StandardsCase5()
    {
        const string text =
            "::: chart id=\"fig-sales\" type=\"bar\" caption=\"销量\"\n" +
            "类别, 一季, 二季\n" +
            "甲, 1.5, 2\n" +
            "乙, 3, 4.25\n" +
            "::: end chart\n";
        var document = PrtParser.Parse(text);
        var chart = FlattenBlocks(document.Root).OfType<ChartBlock>().FirstOrDefault()
            ?? throw new InvalidOperationException("未解析出 ChartBlock");

        if (chart.ChartType != "bar" || chart.Series.Count != 2 || chart.Categories.Count != 2)
        {
            throw new InvalidOperationException(
                $"图表结构不符：type={chart.ChartType} 系列={chart.Series.Count} 分类={chart.Categories.Count}");
        }

        if (Math.Abs(chart.Values[1][1] - 4.25) > 0.0001)
        {
            throw new InvalidOperationException($"第二个分类的第二系列应为 4.25，实际 {chart.Values[1][1]}");
        }

        if (chart.AssignedNumber is null || chart.Caption != "销量")
        {
            throw new InvalidOperationException("图表未取得编号或题注");
        }

        return "bar / 2 系列 / 2 分类 / 数值与编号就绪";
    }

    /// <summary>用例 6：`[[math:…]]` 在行内解析为独立节点，供公式排版器渲染。</summary>
    private static string StandardsCase6()
    {
        var document = PrtParser.Parse("质能关系 [[math:E=mc^2]] 成立。\n");
        var paragraph = FlattenBlocks(document.Root).OfType<ParagraphBlock>().FirstOrDefault()
            ?? throw new InvalidOperationException("未解析出段落");
        var math = paragraph.Inlines.OfType<MathInline>().FirstOrDefault()
            ?? throw new InvalidOperationException("行内公式未解析为 MathInline");

        if (math.Source != "E=mc^2")
        {
            throw new InvalidOperationException("行内公式源码被改写：" + math.Source);
        }

        return "MathInline 源码保持 E=mc^2";
    }

    /// <summary>
    /// 用例 7：附件区标记可定位；两条记录的载荷**含 0x1E 与换行**也能按长度原样读出，
    /// 不按文本切行、不规范化。
    /// </summary>
    private static string StandardsCase7()
    {
        var payload1 = new byte[] { 0x00, 0x1E, (byte)'\n', 0xFF, 0x01 };
        var payload2 = new byte[] { (byte)'h', (byte)'i' };
        var region = AttachmentStore.BuildRegion(new[]
        {
            new AttachmentFile("a.bin", payload1),
            new AttachmentFile("说明.txt", payload2),
        });

        if (AttachmentStore.FindRegionStart(region) != 0)
        {
            throw new InvalidOperationException("附件区标记未定位到偏移 0");
        }

        // 正文里出现相似字面文本但不是标记时不得误判。
        if (AttachmentStore.FindRegionStart("正文 DRT-ATTACH 正文"u8) >= 0)
        {
            throw new InvalidOperationException("正文中的相似文本被误判为附件区");
        }

        if (!AttachmentStore.TryParse(region, out var parsed, out var error))
        {
            throw new InvalidOperationException("附件区解析失败：" + error);
        }

        if (parsed.Count != 2 || parsed[0].Name != "a.bin" || !parsed[0].Data.SequenceEqual(payload1)
            || parsed[1].Name != "说明.txt" || !parsed[1].Data.SequenceEqual(payload2))
        {
            throw new InvalidOperationException("附件文件名或载荷与原字节不一致");
        }

        // 8.6.1 的行尾允许 CR / LF / CRLF：CRLF 标记 + CRLF 头部行也必须能读。
        var crlf = System.Text.Encoding.ASCII.GetBytes("\u001EDRT-ATTACH\u001E\r\n5 a.bin\r\n")
            .Concat(payload1).ToArray();
        if (!AttachmentStore.TryParse(crlf, out var crlfParsed, out var crlfError)
            || crlfParsed.Count != 1 || crlfParsed[0].Name != "a.bin"
            || !crlfParsed[0].Data.SequenceEqual(payload1))
        {
            throw new InvalidOperationException("CRLF 行尾的附件区解析失败：" + crlfError);
        }

        return "2 条记录；载荷含 0x1E / 0xFF 仍逐字节一致；CRLF 行尾可读";
    }

    /// <summary>用例 8：公式排版器接受分式、根式、希腊字母与上下标，不抛异常且产出可见节点。</summary>
    private static string StandardsCase8()
    {
        var span = MathFormatter.Build(
            "\\frac{a}{b}+\\sqrt[n]{x}+\\alpha^{2}+\\sum_{i=1}^{n}i",
            16,
            System.Windows.Media.Brushes.Black,
            new System.Windows.Media.FontFamily("Cambria Math"));
        if (span.Inlines.Count == 0)
        {
            throw new InvalidOperationException("公式排版结果为空");
        }

        var text = new System.Windows.Documents.TextRange(
            span.ContentStart, span.ContentEnd).Text;
        if (!text.Contains('α', StringComparison.Ordinal) || !text.Contains('∑', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("希腊字母或求和符号没有进入排版结果：" + text);
        }

        return "分式 / 根式 / 上下标 / α / ∑ 均有输出";
    }

    /// <summary>用例 9：chart 块的预览容器里确实有 Canvas，且画出了轴线与数据图元。</summary>
    private static string StandardsCase9()
    {
        const string text =
            "::: chart id=\"fig-sales\" type=\"bar\" caption=\"销量\"\n" +
            "类别, 一季, 二季\n" +
            "甲, 1.5, 2\n" +
            "乙, 3, 4.25\n" +
            "::: end chart\n";
        var document = PrtParser.Parse(text);
        var result = new PreviewBuilder(new PreviewStyle(PrtTheme.BuiltIn("default", out _))).Build(document);
        var canvas = result.Document.Blocks
            .OfType<System.Windows.Documents.BlockUIContainer>()
            .Select(container => container.Child)
            .OfType<System.Windows.Controls.StackPanel>()
            .SelectMany(panel => panel.Children.OfType<System.Windows.Controls.Viewbox>()
                .Select(view => view.Child).OfType<System.Windows.Controls.Canvas>())
            .FirstOrDefault() ?? throw new InvalidOperationException("预览中没有图表的 Canvas");

        if (canvas.Children.Count < 5)
        {
            throw new InvalidOperationException($"图表图元过少（{canvas.Children.Count}），可能没有画数据");
        }

        return $"Canvas 图元 {canvas.Children.Count} 个（轴 / 柱 / 标签）";
    }

    /// <summary>用例 10：虚拟预览不是降级卡——chart 仍有 Canvas，equation / 行内公式有实际文字。</summary>
    private static string StandardsCase10()
    {
        const string text =
            "质能关系 [[math:E=mc^2]] 成立。\n\n" +
            "::: chart id=\"fig-v\" type=\"bar\" caption=\"销量\"\n" +
            "类别, 一季, 二季\n" +
            "甲, 1.5, 2\n" +
            "乙, 3, 4.25\n" +
            "::: end chart\n\n" +
            "::: equation id=\"eq-v\" caption=\"质能方程\"\n" +
            "E = mc^2\n" +
            "::: end equation\n";
        var document = PrtParser.Parse(text);
        var builder = new VirtualPreviewBuilder(new PreviewStyle(PrtTheme.BuiltIn("default", out _)));
        var blocks = FlattenBlocks(document.Root).ToList();

        var paragraph = blocks.OfType<ParagraphBlock>().First();
        var paragraphElement = builder.RenderBlock(paragraph);
        var paragraphText = paragraphElement as System.Windows.Controls.TextBlock;
        var paragraphBody = paragraphText is null ? string.Empty : InlinesText(paragraphText.Inlines);
        if (!paragraphBody.Contains("E=mc", StringComparison.Ordinal))
        {
            var kinds = string.Join(",", paragraph.Inlines.Select(i => i.GetType().Name));
            throw new InvalidOperationException(
                $"虚拟预览的行内公式没有实际文字（行内类型：{kinds}；文本：「{paragraphBody}」）");
        }

        var chartElement = (System.Windows.Controls.StackPanel)builder.RenderBlock(
            blocks.OfType<ChartBlock>().First());
        var canvas = chartElement.Children.OfType<System.Windows.Controls.Viewbox>()
            .Select(view => view.Child).OfType<System.Windows.Controls.Canvas>().FirstOrDefault();
        if (canvas is null || canvas.Children.Count < 5)
        {
            throw new InvalidOperationException("虚拟预览的 chart 没有画出图元");
        }

        var equationElement = (System.Windows.Controls.StackPanel)builder.RenderBlock(
            blocks.OfType<EquationBlock>().First());
        var equationText = equationElement.Children.OfType<System.Windows.Controls.TextBlock>().FirstOrDefault();
        var equationBody = equationText is null ? string.Empty : InlinesText(equationText.Inlines);
        if (!equationBody.Contains("E = mc", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("虚拟预览的 equation 仍按纯文本降级");
        }

        return $"行内公式「{paragraphBody}」；chart 图元 {canvas.Children.Count} 个；equation 有排版结果";
    }

    /// <summary>用例 11：在已有附件区末尾追加记录时旧字节不动，新记录可读回，非法文件名被拒绝。</summary>
    private static string StandardsCase11()
    {
        var oldRegion = AttachmentStore.BuildRegion(new[]
        {
            new AttachmentFile("旧 文件.txt", new byte[] { 1, 2, 3 }),
        });
        var added = AttachmentStore.Append(oldRegion, new[]
        {
            new AttachmentFile("新.bin", new byte[] { 0, 0x1E, 10, 0xFF }),
        });
        if (added.Length <= oldRegion.Length || !added.AsSpan(0, oldRegion.Length).SequenceEqual(oldRegion))
        {
            throw new InvalidOperationException("追加改动了已有附件区的字节");
        }

        if (!AttachmentStore.TryParse(added, out var parsed, out var error) || parsed.Count != 2
            || parsed[1].Name != "新.bin" || !parsed[1].Data.AsSpan().SequenceEqual(new byte[] { 0, 0x1E, 10, 0xFF }))
        {
            throw new InvalidOperationException("追加后的附件区读不回来：" + error);
        }

        var fresh = AttachmentStore.Append(null, new[] { new AttachmentFile("a.txt", new byte[] { 9 }) });
        var freshError = string.Empty;
        if (AttachmentStore.FindRegionStart(fresh) != 0
            || !AttachmentStore.TryParse(fresh, out var freshParsed, out freshError) || freshParsed.Count != 1)
        {
            throw new InvalidOperationException("从零新建附件区失败：" + freshError);
        }

        var rejected = false;
        try
        {
            AttachmentStore.Append(null, new[] { new AttachmentFile("bad\nname.txt", new byte[] { 1 }) });
        }
        catch (ArgumentException)
        {
            rejected = true;
        }

        if (!rejected)
        {
            throw new InvalidOperationException("含换行符的文件名未被拒绝");
        }

        return "旧区字节原样保留，追加后 2 条均可读，非法文件名被拒";
    }

    /// <summary>用例 12：扩展 LaTeX 命令（二项式、上划线、向量 / 帽子、空定界符、array 列说明）能排版。</summary>
    private static string StandardsCase12()
    {
        const string source =
            "\\binom{n}{k}+\\overline{AB}+\\vec{v}+\\hat{x}+\\sqrt[3]{z}+a\\in A\\Rightarrow b"
            + "+\\left.x\\right|+\\begin{array}{cc}1&2\\\\3&4\\end{array}";
        var span = MathFormatter.Build(
            source,
            16,
            System.Windows.Media.Brushes.Black,
            new System.Windows.Media.FontFamily("Cambria Math"));
        var text = MathInlineText(span);
        foreach (var expected in new[] { "n", "k", "AB", "v", "x", "z", "∈", "⇒", "1", "2", "3", "4" })
        {
            if (!text.Contains(expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"扩展公式缺少「{expected}」：{text}");
            }
        }

        if (text.Contains("cc", StringComparison.Ordinal) || text.Contains('.', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("列格式说明或空定界符点号漏进了公式文字：" + text);
        }

        return "二项式 / 上划线 / 重音 / ∈ / ⇒ / array 列说明与空定界符均正确";
    }

    private static string MathInlineText(System.Windows.Documents.Inline inline)
    {
        switch (inline)
        {
            case System.Windows.Documents.Run run:
                return run.Text;
            case System.Windows.Documents.Span span:
                var builder = new System.Text.StringBuilder();
                foreach (var child in span.Inlines)
                {
                    builder.Append(MathInlineText(child));
                }

                return builder.ToString();
            case System.Windows.Documents.LineBreak:
                return " ";
            case System.Windows.Documents.InlineUIContainer container:
                return MathElementText(container.Child);
            default:
                return string.Empty;
        }
    }

    private static string MathElementText(System.Windows.UIElement element) => element switch
    {
        System.Windows.Controls.TextBlock block => InlinesText(block.Inlines),
        System.Windows.Controls.Border border => border.Child is System.Windows.UIElement child ? MathElementText(child) : string.Empty,
        System.Windows.Controls.Panel panel => string.Concat(panel.Children.OfType<System.Windows.UIElement>().Select(MathElementText)),
        _ => string.Empty,
    };

    /// <summary>把 TextBlock 的行内树摊平成文字（TextBlock.Text 在纯 Inlines 模式下为空）。</summary>
    private static string InlinesText(System.Windows.Documents.InlineCollection inlines)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var inline in inlines)
        {
            AppendInlineText(inline, builder);
        }

        return builder.ToString();
    }

    private static void AppendInlineText(System.Windows.Documents.Inline inline, System.Text.StringBuilder builder)
    {
        switch (inline)
        {
            case System.Windows.Documents.Run run:
                builder.Append(run.Text);
                break;
            case System.Windows.Documents.Span span:
                foreach (var child in span.Inlines)
                {
                    AppendInlineText(child, builder);
                }
                break;
            case System.Windows.Documents.LineBreak:
                builder.Append(' ');
                break;
        }
    }
}
