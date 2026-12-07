using System.Windows.Documents;
using Prt.App.Rendering;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Export;
using Prt.Core.Rendering;
using Prt.Core.Computation;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Compiler;
using Prt.Prta.Engine.Runtime;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：PRTA 计算的**真实执行链路**（12 章 / 14–15 章）。
/// <para>
/// 这一组盯的是「文档说得出、运行时做得到」：定点数语义、端口显示五种形态、
/// 失败只污染失败块的端口、非标准计算构造要报错、HTML 导出也要就地显示。
/// 每条断言都取一个能在标准里指出出处的事实，而不是「跑通就算过」。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    private static void RunComputeFlowCases(CaseRunner runner)
    {
        runner.Check("致命错误时本次运行不产生任何输出（21.4.2 原子性），失败端口显示错误（15.11.3）", () =>
        {
            const string text = "好：[[output:好]] 错：[[output:错]] 空：[[output:空]]\n\n"
                                + "::: run\nLOAD r0, 7\nEMIT @好, r0\n::: end run\n\n"
                                + "::: run\nDIV r0, 7, 0\nEMIT @错, r0\n::: end run\n";
            var good = PortText(text, "好");
            var bad = PortText(text, "错");
            var empty = PortText(text, "空");

            // 21.4.2：错误发生在 ⑥ 之前，本次运行的所有输出（含此前成功块）一并丢弃。
            AssertEqual(string.Empty, good, "此前的成功块（原子性要求一并丢弃）");
            if (!bad.Contains("E_NUM", StringComparison.Ordinal) || !bad.StartsWith("[错误]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("失败端口未按 15.11.3 显示错误：" + bad);
            }

            AssertEqual(string.Empty, empty, "未写端口（15.5：0 项为空列表）");
            return $"好=（已丢弃），错={bad}，空=（空白）";
        });

        runner.Check("多值每值一行、映射键按码点升序（15.11.2）", () =>
        {
            const string text = "多：[[output:多]]\n\n映：[[output:映]]\n\n"
                                + "::: run\nLOAD r0, 1\nEMIT @多, r0\nLOAD r1, 2\nEMIT @多, r1\n"
                                + "VAR m: Map\nMAP_NEW m\nMAP_SET m, \"名称\", \"乙\"\nMAP_SET m, \"价格\", 100\nEMIT @映, m\n::: end run\n";
            var many = PortText(text, "多");
            AssertEqual("1\n2", many, "多值端口");

            var map = PortText(text, "映");
            var expected = "价格: 100\n名称: 乙";
            AssertEqual(expected, map, "映射显示");
            return many.Replace("\n", "⏎", StringComparison.Ordinal) + " / " + map.Replace("\n", "⏎", StringComparison.Ordinal);
        });

        runner.Check("控制流：WHILE 累加、IF 分支、BREAK 跳出（14.5）", () =>
        {
            const string text = "和：[[output:和]] 断：[[output:断]]\n\n"
                                + "::: run\nVAR i: Integer = 0\nVAR s: Integer = 0\n"
                                + "WHILE i, <, 10\nADD s, s, i\nADD i, i, 1\nENDWHILE\nEMIT @和, s\n"
                                + "VAR k: Integer = 0\nWHILE k, <, 100\nADD k, k, 1\nIF k, ==, 3\nBREAK\nENDIF\nENDWHILE\nEMIT @断, k\n::: end run\n";
            var sum = PortText(text, "和");
            var broken = PortText(text, "断");
            AssertEqual("45", sum, "0+1+…+9");
            AssertEqual("3", broken, "BREAK 在 k=3 跳出");
            return $"和={sum}，断={broken}";
        });

        runner.Check("函数：`::: func` + CALL/RETURN 取回返回值（14.6）", () =>
        {
            const string text = "值：[[output:值]]\n\n::: run\nCALL @三倍, r0, 7\nEMIT @值, r0\n::: end run\n\n"
                                + "::: func 三倍(x)\nMUL r0, x, 3\nRETURN r0\n::: end func\n";
            var value = PortText(text, "值");
            AssertEqual("21", value, "三倍(7)");
            return value;
        });
    }

    /// <summary>解析期判定、资源限额，以及四个渲染面上的就地显示。</summary>
    private static void RunComputeRenderCases(CaseRunner runner)
    {
        runner.Check("`::: set` 报 PRT0021（12 章「唯一计算原则」）", () =>
        {
            var document = PrtParser.Parse("::: set 分数 = 85\n\n正文。\n", new PrtOptions { EnableComputation = true });
            var codes = string.Join(",", document.SortedDiagnostics.Select(d => d.Code));
            if (!document.SortedDiagnostics.Any(d => d.Code == PrtDiagnosticCodes.ComputationSyntax
                                                     && d.Severity == DiagnosticSeverity.Error))
            {
                throw new InvalidOperationException("`::: set` 未报 PRT0021：" + codes);
            }

            return "PRT0021 已报";
        });

        runner.Check("端口重复声明报 PRT0020（15.2 文档作用域唯一）", () =>
        {
            var document = PrtParser.Parse("一：[[output:甲]]\n\n二：[[output:甲]]\n\n::: run\nLOAD r0, 1\nEMIT @甲, r0\n::: end run\n",
                new PrtOptions { EnableComputation = true });
            if (!document.SortedDiagnostics.Any(d => d.Code == PrtDiagnosticCodes.ComputationPort))
            {
                throw new InvalidOperationException("重复声明未报 PRT0020："
                                                    + string.Join(",", document.SortedDiagnostics.Select(d => d.Code)));
            }

            return "PRT0020 已报";
        });

        runner.Check("预算耗尽报 E_RESOURCE 并显示在端口上（18.1）", () =>
        {
            const string text = "值：[[output:值]]\n\n::: run\nVAR i: Integer = 0\n"
                                + "WHILE i, <, 100000000\nADD i, i, 1\nENDWHILE\nEMIT @值, i\n::: end run\n";
            var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var port = document.Root.Children.OfType<ParagraphBlock>()
                .SelectMany(p => p.Inlines)
                .OfType<OutputPortInline>()
                .FirstOrDefault();
            if (port is null || port.Value is null || !port.Value.Contains("E_RESOURCE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("超预算未收敛成 E_RESOURCE 显示：" + (port?.Value ?? "（无端口）"));
            }

            return port.Value;
        });

        runner.Check("屏上预览（WPF FlowDocument）就地显示结果（15.11）", () =>
        {
            const string text = "合计：[[output:合计]]\n\n::: run\nLOAD r0, 0.1\nLOAD r1, 0.2\nADD r2, r0, r1\nEMIT @合计, r2\n::: end run\n";
            var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var preview = new PreviewBuilder(new PreviewStyle(PrtTheme.BuiltIn("default", out _))).Build(document);
            var shown = new TextRange(preview.Document.ContentStart, preview.Document.ContentEnd).Text;
            if (!shown.Contains("0.30", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("屏上预览未显示计算结果：" + shown.Trim());
            }

            if (shown.Contains("output:合计", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("屏上预览仍在显示端口原文：" + shown.Trim());
            }

            return "预览文本＝「" + shown.Trim().Replace("\r\n", " ", StringComparison.Ordinal) + "」";
        });

        runner.Check("HTML 导出就地显示结果（15.11）；关掉计算则退回 `output:ID`（11.2）", () =>
        {
            const string text = "合计：[[output:合计]]\n\n::: run\nLOAD r0, 0.1\nLOAD r1, 0.2\nADD r2, r0, r1\nEMIT @合计, r2\n::: end run\n";
            var on = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var html = HtmlRenderer.Render(on);
            if (!html.Contains("prt-output", StringComparison.Ordinal) || !html.Contains("0.30", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("HTML 未就地显示结果");
            }

            var off = PrtParser.Parse(text, new PrtOptions());
            var plain = PlainTextRenderer.Render(off);
            if (!plain.Contains("output:合计", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("关闭计算后未按 11.2 降级：" + plain.Trim());
            }

            return $"打开：就地 0.30（HTML {html.Length} 字符）；关闭：{plain.Trim()}";
        });
    }

    /// <summary>
    /// 按端口 id 取就地显示的文本（走真实解析 + 计算阶段，不绕近路）。
    /// 运行失败本身会带一条 PRT0022 —— 那正是要断言的现象，所以只把**其它**错误当夹具问题。
    /// </summary>
    private static string PortText(string text, string portId)
    {
        var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
        var unexpected = document.SortedDiagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error
                                                                      && d.Code != PrtDiagnosticCodes.ComputationFailed);
        if (unexpected is not null)
        {
            throw new InvalidOperationException("夹具本身解析失败：" + unexpected.Format());
        }

        var port = document.Root.Children.OfType<ParagraphBlock>()
            .SelectMany(p => p.Inlines)
            .OfType<OutputPortInline>()
            .FirstOrDefault(p => p.PortId == portId || p.IsVariable && p.VariableName == portId);
        if (port is null)
        {
            throw new InvalidOperationException("文档里找不到端口「" + portId + "」");
        }

        return port.Value ?? string.Empty;
    }
}
