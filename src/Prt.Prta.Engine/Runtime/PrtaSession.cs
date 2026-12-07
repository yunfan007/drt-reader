using System.Globalization;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一次「文档运行期」的会话（15.9）：初始运行 + 后续事件调用，共享同一份端口与计算变量状态。
/// <para>
/// **为什么需要它**：<see cref="PrtaRunner"/> 的一次性运行跑完就丢掉解释器。交互组件要求
/// 「点一下按钮，处理器在**当前文档状态**上再跑一次」，因此状态必须留在会话里，
/// 而每次事件调用的**预算独立计费**（15.9 第 3 条）：每次调用换一个解释器，只是拿上一轮的状态做种子。
/// </para>
/// <para>
/// **原子性**：事件调用失败时**不并入**它写出的任何内容（21.4.2）；会话状态保持调用前的样子，
/// 调用方只需展示错误。处理器按到达顺序串行执行由宿主保证（<see cref="Raise"/> 本身不排队）。
/// </para>
/// </summary>
public sealed class PrtaSession
{
    private readonly List<BlockAnalysis> _blocks;
    private readonly Dictionary<string, BlockAnalysis> _byId;
    private readonly List<PrtaClass> _classes;
    private readonly List<string> _ports;
    private readonly PrtaRunOptions _options;

    private Dictionary<string, List<PrtaValue>> _portValues;
    private Dictionary<string, PrtaValue> _variables;

    private PrtaSession(
        List<BlockAnalysis> blocks,
        List<PrtaClass> classes,
        List<string> ports,
        PrtaRunOptions options,
        List<PrtaComponent> components,
        Dictionary<string, List<PrtaValue>> portValues,
        Dictionary<string, PrtaValue> variables,
        List<PrtaDiagnostic> diagnostics)
    {
        _blocks = blocks;
        _byId = new Dictionary<string, BlockAnalysis>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            _byId[block.Block.Id] = block;
        }

        _classes = classes;
        _ports = ports;
        _options = options;
        Components = components;
        _portValues = portValues;
        _variables = variables;
        Diagnostics = diagnostics;
    }

    /// <summary>静态校验诊断（非空时初始运行没有执行任何块）。</summary>
    public IReadOnlyList<PrtaDiagnostic> Diagnostics { get; }

    /// <summary>初始运行的失败（第一个失败块）；成功时为 <c>null</c>。</summary>
    public PrtaRunError? Error { get; private set; }

    /// <summary>文档中声明的交互组件（按声明顺序）。</summary>
    public IReadOnlyList<PrtaComponent> Components { get; }

    /// <summary>端口当前值（只读快照，按 EMIT 顺序）。</summary>
    public IReadOnlyList<PrtaValue> PortValues(string portId) =>
        _portValues.TryGetValue(portId, out var values) ? values : [];

    /// <summary>计算变量当前值。</summary>
    public IReadOnlyDictionary<string, PrtaValue> Variables => _variables;

    /// <summary>
    /// 建立会话并完成初始运行（等同 <see cref="PrtaRunner"/> 一次性运行的六阶段语义：
    /// 先静态校验，再按文档顺序逐块执行；组件块不执行）。
    /// </summary>
    /// <returns>静态错误时返回 <c>null</c>，诊断从 <paramref name="diagnostics"/> 取。</returns>
    public static PrtaSession? Create(
        IReadOnlyList<PrtaBlock> blocks,
        IEnumerable<string> portIds,
        IReadOnlyList<PrtaClassSource> classSources,
        PrtaRunOptions? runOptions,
        out List<PrtaDiagnostic> diagnostics,
        out PrtaRunError? error)
    {
        diagnostics = [];
        error = null;
        var options = (runOptions ?? new PrtaRunOptions()).Clamp();
        var analysis = PrtaAnalyzer.AnalyzeDocument(blocks, new PrtaCompileOptions(), diagnostics, classSources);
        foreach (var body in analysis.AllBodies)
        {
            if (!body.IsComponent)
            {
                PrtaAnalyzer.CheckControlFlow(body.Instructions, body.Block.Id, diagnostics);
            }
        }

        if (diagnostics.Count > 0)
        {
            return null;
        }

        var ports = portIds as IReadOnlyList<string> ?? [.. portIds];
        var portValues = new Dictionary<string, List<PrtaValue>>(StringComparer.Ordinal);
        foreach (var portId in ports)
        {
            portValues[portId] = [];
        }

        var components = new List<PrtaComponent>();
        foreach (var block in analysis.Blocks)
        {
            if (block.IsComponent)
            {
                components.Add(ToComponent(block));
            }
        }

        // 事件处理器是普通运行块，但**不参与加载期执行**：它要的是事件载荷，
        // 在加载期拿不到载荷、跑一次只会在文档上留下「没人点也加了一次」的假结果（15.9）。
        var handlers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var component in components)
        {
            foreach (var handlerId in component.Events.Values)
            {
                handlers.Add(handlerId);
            }
        }

        var interpreter = new PrtaInterpreter(analysis.Blocks, analysis.Classes, ports, options);
        var failed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in analysis.Blocks.OrderBy(b => b.Block.DocumentIndex))
        {
            if (block.IsComponent
                || IsPortBlock(block)
                || IsFunctionBlock(block)
                || handlers.Contains(block.Block.Id)
                || PrtaAnalyzer.IsUnsafeBlock(block.Block))
            {
                continue;
            }

            var snapshot = interpreter.PortLengths();
            interpreter.BeginBlock();
            try
            {
                interpreter.Execute(block, []);
            }
            catch (PrtaRuntimeException exception)
            {
                error = new PrtaRunError(exception.Code, exception.Message, block.Block.Id, 0);
                failed = DeclaredTargets(block);
                failed.UnionWith(interpreter.TouchedPorts);
                interpreter.RestorePorts(snapshot);
                break;
            }
        }

        var session = new PrtaSession(
            analysis.Blocks,
            analysis.Classes,
            [.. ports],
            options,
            components,
            error is null ? interpreter.PortSnapshot() : new Dictionary<string, List<PrtaValue>>(StringComparer.Ordinal),
            error is null ? interpreter.VariableSnapshot() : new Dictionary<string, PrtaValue>(StringComparer.Ordinal),
            diagnostics)
        {
            Error = error,
        };

        if (error is not null)
        {
            // 21.4.2：本次运行不产生任何可观测输出；失败块写到的端口仍要能指出错误。
            session._portValues = CreateEmptyPorts(ports);
            session.FailedPorts = failed;
        }

        return session;
    }

    /// <summary>初始运行失败时「该显示错误的端口」集合；成功时为空。</summary>
    public IReadOnlySet<string> FailedPorts { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// 触发一次事件调用（15.9）：构造载荷、以全新调用帧与独立预算执行处理器、成功后并入输出。
    /// </summary>
    /// <param name="eventName">事件名（<c>click</c> / <c>change</c> / <c>submit</c>）。</param>
    /// <param name="sourceId">组件 id。</param>
    /// <param name="value">载荷 <c>value</c>：<c>button</c> 为 <c>null</c>，其余按值域给。</param>
    public PrtaEventResult Raise(string eventName, string sourceId, PrtaValue value)
    {
        var component = Components.FirstOrDefault(c => string.Equals(c.Id, sourceId, StringComparison.Ordinal));
        if (component is null)
        {
            return PrtaEventResult.Failure(new PrtaRunError("E_UI", "组件不存在：" + sourceId, sourceId, 0));
        }

        if (!component.Events.TryGetValue(eventName, out var handlerId))
        {
            return PrtaEventResult.Failure(new PrtaRunError(
                "E_UI",
                "组件「" + sourceId + "」未绑定事件：" + eventName,
                sourceId,
                0));
        }

        if (!_byId.TryGetValue(handlerId, out var handler) || handler.IsComponent)
        {
            return PrtaEventResult.Failure(new PrtaRunError(
                "E_UI",
                "事件处理器不存在或不是普通运行块：" + handlerId,
                sourceId,
                0));
        }

        var payload = PrtaValue.NewMap();
        payload.Entries!["event"] = PrtaValue.FromString(eventName);
        payload.Entries!["source"] = PrtaValue.FromString(sourceId);
        payload.Entries!["value"] = value ?? PrtaValue.Null;

        var interpreter = new PrtaInterpreter(_blocks, _classes, _ports, _options, _portValues, _variables);
        interpreter.BeginBlock();
        try
        {
            interpreter.Execute(handler, [payload]);
        }
        catch (PrtaRuntimeException exception)
        {
            // 失败即丢弃本次调用写出的一切（21.4.2），会话状态不动。
            return PrtaEventResult.Failure(new PrtaRunError(exception.Code, exception.Message, handlerId, 0));
        }

        _portValues = interpreter.PortSnapshot();
        _variables = interpreter.VariableSnapshot();
        FailedPorts = new HashSet<string>(StringComparer.Ordinal);
        return PrtaEventResult.Success();
    }

    /// <summary>读组件 <c>bind</c> 目标的当前值（15.8.1 的回显值）；未绑定返回 <c>false</c>。</summary>
    public bool TryReadBinding(PrtaComponent component, out PrtaValue value)
    {
        value = PrtaValue.Null;
        if (component.Bind is not { Length: > 1 } bind)
        {
            return false;
        }

        var target = bind.Trim();
        if (target.StartsWith('@'))
        {
            var sequence = PortValues(target[1..]);
            value = sequence.Count > 0 ? sequence[^1] : PrtaValue.Null;
            return true;
        }

        if (target.StartsWith('$'))
        {
            value = _variables.TryGetValue(target[1..], out var found) ? found : PrtaValue.Null;
            return true;
        }

        return false;
    }

    private static Dictionary<string, List<PrtaValue>> CreateEmptyPorts(IReadOnlyList<string> ports)
    {
        var result = new Dictionary<string, List<PrtaValue>>(StringComparer.Ordinal);
        foreach (var portId in ports)
        {
            result[portId] = [];
        }

        return result;
    }

    private static PrtaComponent ToComponent(BlockAnalysis block)
    {
        var attributes = block.Block.Attributes;
        var events = new Dictionary<string, string>(StringComparer.Ordinal);
        if (attributes.TryGetValue("on", out var on) && !string.IsNullOrWhiteSpace(on))
        {
            foreach (var raw in on.Split(','))
            {
                var pair = raw.Trim();
                var colon = pair.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0 && colon < pair.Length - 1)
                {
                    events[pair[..colon].Trim()] = pair[(colon + 1)..].Trim();
                }
            }
        }

        return new PrtaComponent
        {
            Id = block.Block.Id,
            Ui = attributes.TryGetValue("ui", out var ui) ? ui.Trim() : string.Empty,
            Label = attributes.TryGetValue("label", out var label) ? label : null,
            Bind = attributes.TryGetValue("bind", out var bind) ? bind.Trim() : null,
            Options = attributes.TryGetValue("options", out var options) && !string.IsNullOrWhiteSpace(options)
                ? [.. options.Split('|').Select(o => o.Trim()).Where(o => o.Length > 0)]
                : [],
            Events = events,
        };
    }

    private static bool IsPortBlock(BlockAnalysis block) =>
        string.Equals(block.Block.BlockType, "prtopt", StringComparison.Ordinal);

    private static bool IsFunctionBlock(BlockAnalysis block) =>
        string.Equals(block.Block.BlockType, "func", StringComparison.Ordinal);

    private static HashSet<string> DeclaredTargets(BlockAnalysis analysis)
    {
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var instruction in analysis.Instructions)
        {
            if (string.Equals(instruction.Opcode, "EMIT", StringComparison.OrdinalIgnoreCase)
                && instruction.Operands.Count > 0
                && instruction.Operands[0].Kind == OperandKind.PortRef
                && instruction.Operands[0].Detail is { Length: > 0 } portId)
            {
                targets.Add(portId);
            }
        }

        return targets;
    }
}
