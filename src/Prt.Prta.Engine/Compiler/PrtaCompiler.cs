using System.Linq;

namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// PRTA → JavaScript 编译门面。
/// <para>用法：把文档中每个 <c>::: run lang="prt" …</c> 围栏构造为 <see cref="PrtaBlock"/>
/// （按文档声明顺序赋予 <see cref="PrtaBlock.DocumentIndex"/>），调用
/// <see cref="CompileDocument"/> 得到整份目标程序（附录 D 骨架）。</para>
/// </summary>
public static class PrtaCompiler
{
    /// <summary>编译整个文档的运行块集合。静态校验失败时抛出 <see cref="PrtaCompileException"/>。</summary>
    public static string CompileDocument(IEnumerable<PrtaBlock> blocks, PrtaCompileOptions? options = null)
    {
        var result = TryCompileDocument(blocks, options, out var js, out var diagnostics);
        if (!result)
        {
            throw new PrtaCompileException(diagnostics);
        }

        return js;
    }

    /// <summary>尝试编译；返回 false 时 <paramref name="diagnostics"/> 携带全部问题。</summary>
    public static bool TryCompileDocument(
        IEnumerable<PrtaBlock> blocks,
        PrtaCompileOptions? options,
        out string javaScript,
        out IReadOnlyList<PrtaDiagnostic> diagnostics)
    {
        var blockList = blocks as IReadOnlyList<PrtaBlock> ?? [.. blocks];
        var effectiveOptions = options ?? new PrtaCompileOptions();
        var allDiagnostics = new List<PrtaDiagnostic>();

        var analyses = PrtaAnalyzer.Analyze(blockList, effectiveOptions, allDiagnostics);
        foreach (var analysis in analyses)
        {
            if (!analysis.IsComponent)
            {
                PrtaAnalyzer.CheckControlFlow(analysis.Instructions, analysis.Block.Id, allDiagnostics);
            }
        }

        if (allDiagnostics.Count > 0)
        {
            javaScript = string.Empty;
            diagnostics = allDiagnostics;
            return false;
        }

        javaScript = PrtaCodeGenerator.GenerateDocument(analyses, allDiagnostics, effectiveOptions);

        // E_AUDIT：审计翻译产物，禁止出现不安全的 JavaScript 写法（eval / new Function / setTimeout 等）。
        AuditGeneratedCode(javaScript, allDiagnostics);

        // 诊断检查点必须在「生成之后」再判一次：代码生成阶段才会产生的诊断
        // （E_TRANSPILE 未翻译指令、E_AUDIT 产物含禁用写法）如果只在生成前判定，
        // 返回值会是 ok=true 而产物是空壳——这正是早期版本修掉的缺陷 A。
        if (allDiagnostics.Count > 0)
        {
            javaScript = string.Empty;
        }

        diagnostics = allDiagnostics;
        return allDiagnostics.Count == 0;
    }

    /// <summary>审计生成的 JavaScript，禁止出现受限语言特性（附录 C：E_AUDIT）。</summary>
    private static void AuditGeneratedCode(string javaScript, List<PrtaDiagnostic> diagnostics)
    {
        // 禁止的 JavaScript 模式：eval / new Function / setTimeout / setInterval / execScript 等。
        var bannedPatterns = new[]
        {
            "eval(",
            "new Function(",
            "setTimeout(",
            "setInterval(",
            "execScript(",
        };

        foreach (var pattern in bannedPatterns)
        {
            var index = javaScript.IndexOf(pattern, StringComparison.Ordinal);
            if (index >= 0)
            {
                // 找到所在行号。
                var lineStart = javaScript.LastIndexOf('\n', index);
                var line = lineStart < 0 ? 1 : javaScript.Take(lineStart).Count(c => c == '\n') + 2;
                diagnostics.Add(new PrtaDiagnostic(
                    "E_AUDIT", "__transpile__", line,
                    "翻译产物包含禁用的 JavaScript 写法：" + pattern.TrimEnd('(')));
            }
        }
    }

    /// <summary>
    /// 编译单个块（不做跨块校验：CALL 目标存在性、EMIT/LOADPORT 端口写序、组件处理器存在性
    /// 等文档级检查会被跳过）。适用于独立编辑器场景的即时反馈。
    /// </summary>
    public static string CompileBlock(PrtaBlock block, PrtaCompileOptions? options = null)
    {
        var effectiveOptions = options ?? new PrtaCompileOptions();
        effectiveOptions.ValidatePorts = false; // 单块无文档上下文，端口存在性属文档级检查
        var diagnostics = new List<PrtaDiagnostic>();
        var analysis = PrtaAnalyzer.Analyze([block], effectiveOptions, diagnostics);
        PrtaAnalyzer.CheckControlFlow(analysis[0].Instructions, block.Id, diagnostics);
        if (diagnostics.Count > 0)
        {
            throw new PrtaCompileException(diagnostics);
        }

        // 单块模式不产出 env.entry（无文档上下文）。
        var javaScript = PrtaCodeGenerator.GenerateDocument(analysis, diagnostics, new PrtaCompileOptions { EntryBlockId = block.Id });
        AuditGeneratedCode(javaScript, diagnostics);

        // 与 TryCompileDocument 同一口径：生成阶段的诊断（E_TRANSPILE / E_AUDIT）必须让编译失败。
        if (diagnostics.Count > 0)
        {
            throw new PrtaCompileException(diagnostics);
        }

        return javaScript;
    }
}
