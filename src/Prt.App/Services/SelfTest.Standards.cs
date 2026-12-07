using Prt.Core;
using Prt.Core.Diagnostics;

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
}
