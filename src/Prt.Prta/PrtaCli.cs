using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Prt.Core;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Gui;

/// <summary>
/// PRTA 的无界面入口：<c>--compile &lt;文件&gt;</c> 编译一个块体并打印 JS 或诊断，
/// <c>--selftest</c> 跑 PRTA 自己的断言集（不含界面）。
/// <para>
/// 存在的理由：编译器以前只能在图形界面里点「编译」才能验证，
/// 于是「编译成功但产物是空壳」这件事没有任何可复跑的检查能抓住。
/// </para>
/// </summary>
internal static class PrtaCli
{
    public static int Compile(string[] args)
    {
        string body;
        if (args.Length >= 3 && args[1] == "--text")
        {
            body = string.Join(' ', args.Skip(2));
        }
        else if (args.Length >= 2 && File.Exists(args[1]))
        {
            body = File.ReadAllText(args[1], Encoding.UTF8);
        }
        else
        {
            Console.Error.WriteLine("用法：Prt.Prta --compile <文件> | --compile --text <块体>");
            return 2;
        }

        var ok = TryCompile(body, out var javaScript, out var diagnostics);
        if (ok)
        {
            Console.Out.Write(javaScript);
            return 0;
        }

        Console.Error.WriteLine($"编译失败（{diagnostics.Count} 个问题）：");
        foreach (var diagnostic in diagnostics)
        {
            Console.Error.WriteLine(diagnostic.ToString());
        }

        return 1;
    }

    /// <summary>
    /// 文档级运行通道：解析一份 .prt 并执行其中的 <c>::: run</c> 块，打印端口输出与诊断。
    /// <para>
    /// 存在的理由与 <c>--compile</c> 相同：光有「编译成功」证明不了「链路通」。
    /// 这条命令是「文档 → 解析 → 执行 → 端口值」的端到端可复跑证据，
    /// 也是图形界面之外唯一能验证 15.11.1 就地显示数据来源的入口。
    /// </para>
    /// </summary>
    public static int RunDocument(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[1]))
        {
            Console.Error.WriteLine("用法：Prt.Prta --run <文件.prt>");
            return 2;
        }

        var text = File.ReadAllText(args[1], Encoding.UTF8);
        var options = new PrtOptions { EnableComputation = true, RequireDocumentHeader = true };
        var document = PrtParser.Parse(text, options);

        foreach (var diagnostic in document.SortedDiagnostics)
        {
            Console.Error.WriteLine(diagnostic.ToStandardText(Path.GetFileName(args[1])));
        }

        if (document.Computation is not { } result)
        {
            Console.WriteLine("（本文档没有可执行的 run 块）");
            return 0;
        }

        foreach (var port in result.Ports.Values)
        {
            Console.WriteLine($"端口 {port.PortId} = 「{port.DisplayText}」");
        }

        foreach (var variable in result.Variables)
        {
            Console.WriteLine($"变量 ${variable.Key} = 「{variable.Value.ToDisplayText()}」");
        }

        if (result.Error is { } error)
        {
            Console.Error.WriteLine(error.ToString());
            return 1;
        }

        return document.HasErrors ? 1 : 0;
    }

    public static int SelfTest()
    {
        var failures = 0;
        var cases = 0;

        void Report(string name, bool passed, string detail)
        {
            cases++;
            if (!passed)
            {
                failures++;
            }

            Console.WriteLine($"[{(passed ? "通过" : "失败")}] {name} —— {detail}");
        }

        // 1. 正常算术与输出：诊断 0，产物含真实翻译（不是空壳）。
        const string arithmetic = """
            LOAD r0, 3
            LOAD r1, 4
            ADD r2, r0, r1
            LOAD r3, 5
            LOAD r4, 6
            ADD r5, r3, r4
            SUB r6, r2, r5
            LOAD r7, 70
            MUL r8, r6, r7
            EMIT @结果, r8
            """;
        var okArithmetic = TryCompile(arithmetic, out var js, out var diagArithmetic);
        Report("算术块编译成功且诊断 0", okArithmetic && diagArithmetic.Count == 0,
            $"ok={okArithmetic}，诊断 {diagArithmetic.Count} 条");
        Report("产物含 dec.add / dec.sub / dec.mul", js.Contains("dec.add", StringComparison.Ordinal)
            && js.Contains("dec.sub", StringComparison.Ordinal)
            && js.Contains("dec.mul", StringComparison.Ordinal),
            "在生成文本中查找三个运算调用");
        Report("产物含 out.port 端口输出", js.Contains("out.port(\"结果\"", StringComparison.Ordinal),
            "在生成文本中查找端口写出");
        Report("每条指令恰一次 budget.step", CountOccurrences(js, "budget.step()") == 10,
            $"实测 {CountOccurrences(js, "budget.step()")} 次（应有 10 次）");

        // 2. 非法指令：必须 ok=false，不许出现"成功 + 空壳"。
        var okUnknown = TryCompile("FROBNICATE r0", out _, out var diagUnknown);
        Report("不认识的指令判失败", !okUnknown && diagUnknown.Count > 0,
            $"ok={okUnknown}，诊断 {diagUnknown.Count} 条");

        // 3. 控制流不配对：ELSE 先于 IF 必须报错而不是抛栈异常。
        var okElse = TryCompile("ELSE", out _, out var diagElse);
        Report("ELSE 先于 IF 判失败且不抛异常", !okElse && diagElse.Count > 0,
            $"ok={okElse}，诊断 {diagElse.Count} 条");

        // 4. 生成阶段的 E_TRANSPILE 必须真的出现（构造一条解析器根本不会产出的指令，
        //    直接喂给代码生成器——这条断言证明"默认分支不再静默降级成注释"）。
        var analyses = PrtaAnalyzer.Analyze(
            [new PrtaBlock("main", null, null, new Dictionary<string, string>(), 0, "NOP")],
            new PrtaCompileOptions { ValidatePorts = false },
            []);
        analyses[0].Instructions.Add(new ParsedInstruction("FROBNICATE", 1, [], null, null, null));
        var generatorDiagnostics = new List<PrtaDiagnostic>();
        _ = PrtaCodeGenerator.GenerateDocument(analyses, generatorDiagnostics, new PrtaCompileOptions());
        Report("生成阶段对未知操作码记 E_TRANSPILE",
            generatorDiagnostics.Any(d => d.Code == "E_TRANSPILE"),
            $"诊断 {generatorDiagnostics.Count} 条，代码 {string.Join("/", generatorDiagnostics.Select(d => d.Code))}");

        Console.WriteLine($"结果：通过 {cases - failures} 项，失败 {failures} 项。");
        return failures == 0 ? 0 : 1;
    }

    private static bool TryCompile(string body, out string javaScript, out IReadOnlyList<PrtaDiagnostic> diagnostics)
    {
        var block = new PrtaBlock("main", null, null, new Dictionary<string, string>(), 0, body);
        // 单块模式：无文档上下文，端口存在性等文档级检查关闭。
        return PrtaCompiler.TryCompileDocument(
            [block], new PrtaCompileOptions { ValidatePorts = false }, out javaScript, out diagnostics);
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index = checked(index + needle.Length);
        }

        return count;
    }
}



