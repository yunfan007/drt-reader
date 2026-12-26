using Prt.Core.Diagnostics;
using Prt.Core.Parsing;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Compiler;
using Prt.Prta.Engine.Runtime;

namespace Prt.Core.Computation;

/// <summary>
/// 文档级计算阶段（标准 4.5 的阶段 ⑤⑥）：把 <c>::: run</c> 块真的执行一遍，
/// 再把端口序列回填到各自的 <c>[[output:ID]]</c> 位置。
/// <para>
/// **位置很关键**：本阶段在结构解析之后、渲染之前跑。放在渲染之后就只能改字符串，
/// 无法回答「这个 <c>output:ID</c> 是哪一次声明」；放在语法解析之前又没有端口表。
/// </para>
/// <para>
/// **顺序口径**：端口与运行块的先后关系按**源文档行号**排序后赋序号。行号序与块序在正常文档里
/// 完全一致，但「端口写在段落里、运行块在它下面」这种最常见的写法只有行号说得清——
/// 块序号只说明块与块的先后，说不了块内声明的位置。
/// </para>
/// <para>
/// **降级仍完整**：未启用计算时本阶段不执行任何东西，端口节点根本不会产生（行内解析器已按 11.2
/// 降级为原文），因此「关掉计算 = 回到第 11 章的行为」是逐字成立的。
/// </para>
/// </summary>
internal static class ComputationPass
{
    /// <summary>执行文档中的运行块；未启用计算或没有计算结构时返回 <c>null</c>。</summary>
    /// <param name="root">语法树根。</param>
    /// <param name="metadata">文档元数据（供 <c>LOADMETA</c> 读取）。</param>
    /// <param name="options">解析选项（严格模式等）。</param>
    /// <param name="diagnostics">诊断袋。</param>
    /// <param name="session">本次运行建立的计算会话（15.9）；没有可执行内容时为 <c>null</c>。</param>
    public static PrtaRunResult? Run(
        DocumentBlock root,
        PrtMetadata metadata,
        PrtOptions options,
        DiagnosticBag diagnostics,
        out PrtaSession? session)
    {
        session = null;
        var ports = CollectPorts(root, diagnostics);
        var runBlocks = CollectRunBlocks(root);
        var classBlocks = CollectClassBlocks(root);
        if (runBlocks.Count == 0 && classBlocks.Count == 0)
        {
            AnnotateUnrunPorts(ports, "未执行");
            return null;
        }

        var blocks = BuildBlocks(ports, runBlocks);
        var created = PrtaSession.Create(
            blocks,
            ports.Select(p => p.Node.PortId),
            [.. classBlocks.Select(c => c.Source)],
            new PrtaRunOptions { Metadata = MetaNamespace.Build(metadata) },
            out var engineDiagnostics,
            out var error);
        var result = BuildResult(created, ports, engineDiagnostics, error);
        Report(result, runBlocks, classBlocks, diagnostics);
        ApplyPorts(ports, result);
        ApplyVariables(root, created);
        session = created;
        return result;
    }

    /// <summary>把会话结果整理成文档层的运行结果（端口序列 + 变量 + 诊断）。</summary>
    private static PrtaRunResult BuildResult(
        PrtaSession? session,
        List<PortDeclaration> ports,
        IReadOnlyList<PrtaDiagnostic> diagnostics,
        PrtaRunError? error)
    {
        var outputs = new Dictionary<string, PrtaPortOutput>(StringComparer.Ordinal);
        foreach (var port in ports)
        {
            var portId = port.Node.PortId;
            outputs[portId] = new PrtaPortOutput
            {
                PortId = portId,
                Values = session?.PortValues(portId) ?? [],
                Error = error is not null && session is not null && session.FailedPorts.Contains(portId) ? error : null,
                Executed = session is not null,
            };
        }

        return new PrtaRunResult
        {
            Ports = outputs,
            Variables = session?.Variables ?? new Dictionary<string, PrtaValue>(StringComparer.Ordinal),
            Diagnostics = diagnostics,
            Executed = session is not null,
            Error = error,
        };
    }

    /// <summary>把端口序列写回 <c>[[output:ID]]</c> 节点（15.11 的就地显示）。</summary>
    private static void ApplyPorts(List<PortDeclaration> ports, PrtaRunResult result)
    {
        foreach (var port in ports)
        {
            var output = result.Ports.TryGetValue(port.Node.PortId, out var found) ? found : null;
            port.Node.Executed = true;
            port.Node.Value = output?.DisplayText ?? string.Empty;
        }
    }

    /// <summary>按文档顺序收集端口声明（不落诊断的只读版本，事件刷新端口节点时用）。</summary>
    internal static List<PortDeclaration> Ports(DocumentBlock root) => CollectPorts(root, new DiagnosticBag());

    /// <summary>
    /// 把会话现状写回全部 <c>[[output:…]]</c> 节点：端口取端口序列，<c>$变量</c>取变量当前值。
    /// 事件调用成功后走这条路径（15.9 第 4 条「相关 [[output:ID]] 随之更新」）。
    /// </summary>
    internal static void RefreshOutputs(DocumentBlock root, PrtaSession session)
    {
        foreach (var port in Ports(root))
        {
            var portId = port.Node.PortId;
            var output = new PrtaPortOutput
            {
                PortId = portId,
                Values = session.PortValues(portId),
                Error = session.FailedPorts.Contains(portId) ? session.Error : null,
                Executed = true,
            };

            port.Node.Executed = true;
            port.Node.Value = output.DisplayText;
        }

        ApplyVariables(root, session);
    }

    /// <summary>把计算变量的当前值写回 <c>[[output:$name]]</c>；变量尚未建立时显示「未执行」占位（15.11.2）。</summary>
    private static void ApplyVariables(DocumentBlock root, PrtaSession? session)
    {
        foreach (var node in VariableOutputs(root))
        {
            node.Executed = true;
            node.Value = session is not null
                         && session.Variables.TryGetValue(node.VariableName, out var value)
                ? value.ToDisplayText()
                : "未执行";
        }
    }

    /// <summary>按文档顺序收集 <c>[[output:$name]]</c> 变量呈现指令（可重复出现，不参与端口重名检查）。</summary>
    private static List<OutputPortInline> VariableOutputs(DocumentBlock root) =>
        PrtTree.EnumerateInlineLists(root)
            .SelectMany(WalkInlines)
            .OfType<OutputPortInline>()
            .Where(node => node.IsVariable)
            .ToList();

    /// <summary>按文档顺序收集端口声明；同名只取第一次（重复声明已在收集时按错误记录）。</summary>
    private static List<PortDeclaration> CollectPorts(DocumentBlock root, DiagnosticBag diagnostics)
    {
        var result = new List<PortDeclaration>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var list in PrtTree.EnumerateInlineLists(root))
        {
            foreach (var inline in WalkInlines(list))
            {
                if (inline is not OutputPortInline port)
                {
                    continue;
                }

                if (port.IsVariable)
                {
                    // `[[output:$name]]` 只呈现变量，不是可 EMIT 的端口（15.2）。
                    continue;
                }

                if (!seen.Add(port.PortId))
                {
                    diagnostics.Error(
                        PrtDiagnosticCodes.ComputationPort,
                        $"端口「{port.PortId}」在文档内重复声明（15.2 要求文档作用域唯一）",
                        port.Line,
                        port.Column);
                    continue;
                }

                result.Add(new PortDeclaration(port, port.Line));
            }
        }

        return result;
    }

    /// <summary>
    /// 收集可执行块：运行块（<c>::: run</c>）与自编写函数（<c>::: func</c>）。
    /// 函数也进同一张块表（<c>CALL</c> 靠 id 在这里查），但由执行器在顶层跳过它——函数只在被调用时跑。
    /// <para>
    /// <c>lang</c> 不是 <c>prt</c> 的块（如 <c>lang="prts"</c>）**不进块表**：本实现没有 PRTS，
    /// 按 21.8 应降级为静态代码块、绝不能用 PRTA 去"代写"它。
    /// </para>
    /// </summary>
    private static List<RunBlockEntry> CollectRunBlocks(DocumentBlock root)
    {
        var result = new List<RunBlockEntry>();
        var ordinal = 0;
        foreach (var block in PrtTree.WalkBlocks(root))
        {
            if (block is not ComputationBlock computation
                || computation.Kind is not (ComputationKind.Run or ComputationKind.Func)
                || !IsPrtaLanguage(computation.Header))
            {
                continue;
            }

            result.Add(new RunBlockEntry(BuildPrtaBlock(computation, ordinal), block.Line));
            ordinal++;
        }

        return result;
    }

    /// <summary>
    /// 收集类声明块（<c>::: class</c>，15.13.3）。类**不执行**，只把声明交给引擎：
    /// <c>NEW</c> 要找类、<c>CALL @类.方法</c> 要找方法，方法体的静态审计也由引擎一并做。
    /// </summary>
    private static List<ClassBlockEntry> CollectClassBlocks(DocumentBlock root)
    {
        var result = new List<ClassBlockEntry>();
        foreach (var block in PrtTree.WalkBlocks(root))
        {
            if (block is UnknownBlock { TypeName: "class" } classBlock)
            {
                result.Add(new ClassBlockEntry(
                    PrtaClassSource.FromBlock(classBlock.Body, classBlock.Line),
                    classBlock.Line));
            }
        }

        return result;
    }

    /// <summary>
    /// 块头声明的语言是否为本实现执行的 DJA（缺省即 DJA，12.1）。
    /// <para>
    /// 标准 6.0 更名：`lang="pja"` 是规范取值，旧值 `lang="prt"` 必须作为等价别名接受；
    /// 缺省（不写 `lang`）同样是 DJA。`psl` / 旧值 `prts` 指可选后端 DSL，本实现不实现，
    /// 返回 false 后该块按 11 章降级为静态代码块（21.8 要求此时不得报致命错误）。
    /// </para>
    /// </summary>
    private static bool IsPrtaLanguage(string header)
    {
        var parts = ParsingHelpers.ParseHeader(header);
        if (!parts.Parameters.TryGetValue("lang", out var lang) || lang.Trim().Length == 0)
        {
            return true;
        }

        var value = lang.Trim();
        return string.Equals(value, "pja", StringComparison.OrdinalIgnoreCase)
               || string.Equals(value, "prt", StringComparison.OrdinalIgnoreCase)
               || string.Equals(value, "prta", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>把端口与运行块合成引擎的块列表，并按源文档行号赋 <c>DocumentIndex</c>。</summary>
    private static List<PrtaBlock> BuildBlocks(List<PortDeclaration> ports, List<RunBlockEntry> runBlocks)
    {
        var ordered = new List<(int Line, PrtaBlock Block)>(ports.Count + runBlocks.Count);
        foreach (var port in ports)
        {
            ordered.Add((port.Line, new PrtaBlock(
                port.Node.PortId,
                Sig: null,
                BlockType: "prtopt",
                Attributes: new Dictionary<string, string>(StringComparer.Ordinal),
                DocumentIndex: 0,
                Body: string.Empty)));
        }

        foreach (var run in runBlocks)
        {
            ordered.Add((run.Line, run.Block));
        }

        ordered.Sort((a, b) => a.Line.CompareTo(b.Line));

        var result = new List<PrtaBlock>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var block = ordered[i].Block;
            result.Add(new PrtaBlock(block.Id, block.Sig, block.BlockType, block.Attributes, i, block.Body));
        }

        return result;
    }

    private static PrtaBlock BuildPrtaBlock(ComputationBlock computation, int ordinal)
    {
        var header = ParsingHelpers.ParseHeader(computation.Header);
        var attributes = new Dictionary<string, string>(header.Parameters, StringComparer.OrdinalIgnoreCase);
        var blockType = attributes.TryGetValue("type", out var declared) ? declared.Trim() : null;
        string id;
        string? sig = attributes.TryGetValue("sig", out var writtenSig) ? writtenSig : null;

        if (computation.Kind == ComputationKind.Func)
        {
            // `::: func 三倍(a, b)`：名称取首段，括号里是形参名（16.1 的「推荐仅写形参名」写法）。
            var (name, parameters) = SplitFuncHeader(computation.Header);
            id = name;
            sig = parameters.Length > 0 ? parameters : sig;
            blockType = "func";
        }
        else
        {
            id = attributes.TryGetValue("id", out var writtenId) && writtenId.Trim().Length > 0
                ? writtenId.Trim()
                : "run" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        attributes["id"] = id;
        if (sig is not null)
        {
            attributes["sig"] = sig;
        }

        return new PrtaBlock(id, sig, blockType, attributes, ordinal, ExtractBody(computation.Source));
    }

    /// <summary>拆 <c>::: func 名称(形参名…)</c> 的头：返回名称与 <c>(形参名…)</c> 文本。</summary>
    private static (string Name, string Parameters) SplitFuncHeader(string header)
    {
        var text = header.Trim();
        var open = text.IndexOf('(', StringComparison.Ordinal);
        if (open < 0)
        {
            return (text, string.Empty);
        }

        var close = text.LastIndexOf(')');
        var parameters = close > open ? text[open..(close + 1)] : text[open..];
        return (text[..open].Trim(), parameters);
    }

    /// <summary>取围栏行之间的块体（去掉首行与结束围栏行）。</summary>
    private static string ExtractBody(string source)
    {
        var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length <= 1)
        {
            return string.Empty;
        }

        var last = lines.Length - 1;
        while (last > 0 && lines[last].Trim().Length == 0)
        {
            last--;
        }

        // 最后一行是结束围栏（`::: end run` 或 `:::`），不属于块体。
        if (last > 0 && lines[last].TrimStart().StartsWith(":::", StringComparison.Ordinal))
        {
            last--;
        }

        return last < 1 ? string.Empty : string.Join('\n', lines[1..(last + 1)]);
    }

    /// <summary>
    /// 把引擎诊断转成文档诊断：静态问题按错误报，运行失败再补一条 PRT0022。
    /// <para>
    /// 诊断的落点按块 id 找行号；类声明的诊断以类名（或 <c>类名.方法名</c>）为 id，
    /// 因此先查运行块、再查类块、最后退回类块的行——绝不落到文档第 1 行去误导读者。
    /// </para>
    /// </summary>
    private static void Report(
        PrtaRunResult result,
        List<RunBlockEntry> runBlocks,
        List<ClassBlockEntry> classBlocks,
        DiagnosticBag diagnostics)
    {
        foreach (var diagnostic in result.Diagnostics)
        {
            diagnostics.Error(diagnostic.Code, diagnostic.ToString(), LineOf(diagnostic.BlockId, runBlocks, classBlocks), 1);
        }

        if (result.Error is { } error)
        {
            diagnostics.Error(
                PrtDiagnosticCodes.ComputationFailed,
                error.ToString(),
                LineOf(error.BlockId, runBlocks, classBlocks),
                1);
        }
    }

    private static int LineOf(string blockId, List<RunBlockEntry> runBlocks, List<ClassBlockEntry> classBlocks)
    {
        foreach (var entry in runBlocks)
        {
            if (entry.Block.Id == blockId)
            {
                return entry.Line;
            }
        }

        foreach (var entry in classBlocks)
        {
            if (entry.Source.Name == blockId
                || blockId.StartsWith(entry.Source.Name + ".", StringComparison.Ordinal))
            {
                return entry.Line;
            }
        }

        return classBlocks.Count > 0 && runBlocks.Count == 0 ? classBlocks[0].Line : 1;
    }

    private static void AnnotateUnrunPorts(List<PortDeclaration> ports, string placeholder)
    {
        foreach (var port in ports)
        {
            port.Node.Executed = false;
            port.Node.Value = placeholder;
        }
    }

    /// <summary>递归展开行内容器（强调、链接、着色等）里的子节点。</summary>
    private static IEnumerable<PrtInline> WalkInlines(IEnumerable<PrtInline> inlines)
    {
        foreach (var inline in inlines)
        {
            yield return inline;
            var children = inline switch
            {
                EmphasisInline e => e.Children,
                StrikeInline s => s.Children,
                HighlightInline h => h.Children,
                UnderlineInline u => u.Children,
                SuperscriptInline sup => sup.Children,
                SubscriptInline sub => sub.Children,
                ColorInline c => c.Children,
                BackgroundColorInline bg => bg.Children,
                SizeInline size => size.Children,
                LinkInline link => link.Children,
                _ => null,
            };

            if (children is null)
            {
                continue;
            }

            foreach (var child in WalkInlines(children))
            {
                yield return child;
            }
        }
    }
}
