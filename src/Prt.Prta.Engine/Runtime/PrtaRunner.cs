using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 文档级 PRTA 执行的唯一入口：静态校验 → 逐块执行 → 端口结果。
/// <para>
/// **执行模型**：端口块（<c>prtopt</c>，由 <c>[[output:ID]]</c> 合成）只是占位，
/// 组件块（<c>prtui</c>）由事件驱动、不在文首自动执行；其余运行块按文档顺序各执行一次（15.4）。
/// 某个块失败即停止后续块——它的输出序列已经不可信，继续跑只会把半截结果混进文档。
/// </para>
/// <para>
/// **失败不外抛**：任何 <see cref="PrtaRuntimeException"/> 都被收敛成 <see cref="PrtaRunError"/>，
/// 由 <c>[[output:ID]]</c> 处显示 <c>[错误] E_NUM: 除数为零</c>（15.11.3）。
/// </para>
/// </summary>
public static class PrtaRunner
{
    /// <summary>执行整份文档的运行块集合。</summary>
    /// <param name="blocks">按文档顺序排列的全部块（含由端口合成的 <c>prtopt</c> 块）。</param>
    /// <param name="portIds">文档中声明过的端口 id，顺序即声明顺序。</param>
    /// <param name="compileOptions">静态校验选项；<c>null</c> 表示按文档级默认（校验端口写序）。</param>
    /// <param name="runOptions">资源限额；<c>null</c> 表示 18.1 的默认值。</param>
    public static PrtaRunResult Run(
        IReadOnlyList<PrtaBlock> blocks,
        IEnumerable<string> portIds,
        PrtaCompileOptions? compileOptions = null,
        PrtaRunOptions? runOptions = null)
        => Run(blocks, portIds, [], compileOptions, runOptions);

    /// <summary>执行整份文档：块表之外再带上类声明（13.13，<c>NEW</c> / <c>CALL @类.方法</c> 的目标）。</summary>
    /// <param name="blocks">按文档顺序排列的全部块（含由端口合成的 <c>prtopt</c> 块）。</param>
    /// <param name="portIds">文档中声明过的端口 id，顺序即声明顺序。</param>
    /// <param name="classSources">文档中声明的自定义类块（按出现顺序）。</param>
    /// <param name="compileOptions">静态校验选项；<c>null</c> 表示按文档级默认（校验端口写序）。</param>
    /// <param name="runOptions">资源限额；<c>null</c> 表示 18.1 的默认值。</param>
    public static PrtaRunResult Run(
        IReadOnlyList<PrtaBlock> blocks,
        IEnumerable<string> portIds,
        IReadOnlyList<PrtaClassSource> classSources,
        PrtaCompileOptions? compileOptions = null,
        PrtaRunOptions? runOptions = null)
    {
        var ports = portIds as IReadOnlyList<string> ?? [.. portIds];
        var options = (runOptions ?? new PrtaRunOptions()).Clamp();
        var diagnostics = new List<PrtaDiagnostic>();
        var analysis = PrtaAnalyzer.AnalyzeDocument(
            blocks,
            compileOptions ?? new PrtaCompileOptions(),
            diagnostics,
            classSources);
        foreach (var body in analysis.AllBodies)
        {
            if (!body.IsComponent)
            {
                PrtaAnalyzer.CheckControlFlow(body.Instructions, body.Block.Id, diagnostics);
            }
        }

        if (diagnostics.Count > 0)
        {
            return NotExecuted(ports, diagnostics);
        }

        var interpreter = new PrtaInterpreter(analysis.Blocks, analysis.Classes, ports, options);
        var (error, failedPorts) = ExecuteAll(analysis.Blocks, interpreter);
        return new PrtaRunResult
        {
            Ports = BuildPorts(ports, interpreter, error, failedPorts),
            Variables = error is null
                ? new Dictionary<string, PrtaValue>(interpreter.Variables, StringComparer.Ordinal)
                : new Dictionary<string, PrtaValue>(StringComparer.Ordinal),
            Diagnostics = diagnostics,
            Executed = true,
            Error = error,
        };
    }

    private static PrtaRunResult NotExecuted(IReadOnlyList<string> ports, IReadOnlyList<PrtaDiagnostic> diagnostics)
    {
        var result = new Dictionary<string, PrtaPortOutput>(StringComparer.Ordinal);
        foreach (var portId in ports)
        {
            result[portId] = new PrtaPortOutput { PortId = portId, Values = [], Executed = false };
        }

        return new PrtaRunResult
        {
            Ports = result,
            Variables = new Dictionary<string, PrtaValue>(StringComparer.Ordinal),
            Diagnostics = diagnostics,
            Executed = false,
        };
    }

    private static (PrtaRunError? Error, IReadOnlySet<string> FailedPorts) ExecuteAll(
        IReadOnlyList<BlockAnalysis> analyses,
        PrtaInterpreter interpreter)
    {
        var none = (IReadOnlySet<string>)new HashSet<string>(StringComparer.Ordinal);
        foreach (var analysis in analyses.OrderBy(a => a.Block.DocumentIndex))
        {
            if (analysis.IsComponent || IsPortBlock(analysis) || IsFunctionBlock(analysis))
            {
                continue;
            }

            // 不安全块在任何情况下都不得自动执行（18.3）；本实现不提供不安全运行时，直接跳过。
            if (PrtaAnalyzer.IsUnsafeBlock(analysis.Block))
            {
                continue;
            }

            var snapshot = SnapshotPorts(interpreter);
            interpreter.BeginBlock();
            try
            {
                interpreter.Execute(analysis, []);
            }
            catch (PrtaRuntimeException exception)
            {
                // 「失败块的输出端口」= 静态看它 EMIT 到哪些端口（运行时已写到的再并进来）。
                // 只看运行时触碰会漏掉「算到一半就炸、还没 EMIT 的那个端口」，那块最该显示错误。
                var failed = DeclaredTargets(analysis);
                failed.UnionWith(interpreter.TouchedPorts);
                RestorePorts(interpreter, snapshot);
                return (new PrtaRunError(exception.Code, exception.Message, analysis.Block.Id, 0), failed);
            }
        }

        return (null, none);
    }

    /// <summary>静态收集一个块 <c>EMIT</c> 到的端口集合（带回滚无关的目标判定）。</summary>
    private static HashSet<string> DeclaredTargets(BlockAnalysis analysis)
    {
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var instruction in analysis.Instructions)
        {
            if (!string.Equals(instruction.Opcode, "EMIT", StringComparison.OrdinalIgnoreCase)
                || instruction.Operands.Count == 0)
            {
                continue;
            }

            var destination = instruction.Operands[0];
            if (destination.Kind == OperandKind.PortRef && destination.Detail is { Length: > 0 } portId)
            {
                targets.Add(portId);
            }
        }

        return targets;
    }

    /// <summary>
    /// 每个运行块各自的输出在**成功之后**才提交（4.5 的两步交付）。失败块已追加的部分要回滚，
    /// 否则文档会显示「一半的结果」——那比显示错误更危险。
    /// </summary>
    private static Dictionary<string, int> SnapshotPorts(PrtaInterpreter interpreter)
    {
        var snapshot = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var port in interpreter.PortIds)
        {
            snapshot[port] = interpreter.PortValues(port).Count;
        }

        return snapshot;
    }

    private static void RestorePorts(PrtaInterpreter interpreter, Dictionary<string, int> snapshot)
    {
        foreach (var pair in snapshot)
        {
            interpreter.TruncatePort(pair.Key, pair.Value);
        }
    }

    private static Dictionary<string, PrtaPortOutput> BuildPorts(
        IReadOnlyList<string> ports,
        PrtaInterpreter interpreter,
        PrtaRunError? error,
        IReadOnlySet<string> failedPorts)
    {
        var result = new Dictionary<string, PrtaPortOutput>(StringComparer.Ordinal);
        foreach (var portId in ports)
        {
            // 21.4.2 原子性：致命错误发生在 ⑥ 之前时，本次运行对文档**不产生任何可观测输出**——
            // 包括此前已成功的块。它们的结果只是"已写入输出缓冲"，还没交付给文档。
            // 失败块写到的端口仍显示错误（15.11.3 的诊断样式，不是"输出"）。
            var values = error is null ? interpreter.PortValues(portId) : [];
            result[portId] = new PrtaPortOutput
            {
                PortId = portId,
                Values = [.. values],
                Error = error is not null && failedPorts.Contains(portId) ? error : null,
                Executed = true,
            };
        }

        return result;
    }

    private static bool IsPortBlock(BlockAnalysis analysis) =>
        string.Equals(analysis.Block.BlockType, "prtopt", StringComparison.Ordinal);

    /// <summary>自编写函数块只在 <c>CALL</c> 时执行，顶层遍历必须跳过它（12.1）。</summary>
    private static bool IsFunctionBlock(BlockAnalysis analysis) =>
        string.Equals(analysis.Block.BlockType, "func", StringComparison.Ordinal);
}
