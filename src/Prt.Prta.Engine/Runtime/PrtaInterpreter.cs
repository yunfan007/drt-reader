using System.Diagnostics;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// PRTA 的树遍历解释器：把一份已通过静态校验的指令表在宿主里真的执行出来。
/// <para>
/// **为什么是解释器而不是 JavaScript 引擎**：12.1 允许「先转译为受限 JavaScript，再由宿主执行」，
/// 但本项目的硬约束是零 WebView、零浏览器内核，宿主里根本没有 JS 求值环境。
/// 12.2.1 把数值语义钉死在整数域、12.4 又要求结果确定，因此换一个执行载体不改变任何可观察结果——
/// 同一段程序在转译执行与解释执行下必须逐位一致，这一点由自检逐条比对。
/// </para>
/// <para>
/// **边界**：端口与计算变量是文档级共享状态（15.3 / 15.5），寄存器 / 形参槽 / 堆栈槽是帧级的。
/// 所有失败都以 <see cref="PrtaRuntimeException"/> 向上抛，由 <see cref="PrtaRunner"/> 收敛成错误记录，
/// 解释器自身不向调用方抛异常。
/// </para>
/// </summary>
internal sealed partial class PrtaInterpreter
{
    private const int RegisterCount = 16;
    private const int ParamCount = 8;

    private readonly Dictionary<string, BlockAnalysis> _blocks;
    private readonly Dictionary<string, PrtaClass> _classes;
    private readonly Dictionary<string, List<PrtaValue>> _ports;
    private readonly Dictionary<string, PrtaValue> _variables;
    private readonly HashSet<string> _touched = new(StringComparer.Ordinal);
    private readonly PrtaObjectRegistry _objects = new();
    private readonly PrtaRunOptions _options;
    private readonly PrtaMetaValues _meta;
    // 墙钟只量**执行**，且从第 2 步起算：第 1 步顺带承担「首次进入解释器」的固定成本——
    // Prt.Prta.Engine 是新程序集，首次执行要把它从磁盘拉进来、走完 JIT、还要过杀软实时扫描，
    // 实测在发布目录里能占到 1 s 以上。那笔开销与脚本本身无关，算进 18.1 的 1000 ms 墙钟
    // 会把一条 6 条指令的脚本判成「执行超时（上限 1000 毫秒）」（发布版自检实测复现）。
    private readonly Stopwatch _clock = new();

    private long _steps;
    private bool _halted;
    private int _line;

    public PrtaInterpreter(
        IReadOnlyList<BlockAnalysis> analyses,
        IReadOnlyList<PrtaClass> classes,
        IEnumerable<string> portIds,
        PrtaRunOptions options,
        IReadOnlyDictionary<string, List<PrtaValue>>? seedPorts = null,
        IReadOnlyDictionary<string, PrtaValue>? seedVariables = null)
    {
        _options = options;
        _meta = options.Metadata ?? PrtaMetaValues.Empty;
        _blocks = new Dictionary<string, BlockAnalysis>(StringComparer.Ordinal);
        foreach (var analysis in analyses)
        {
            _blocks[analysis.Block.Id] = analysis;
        }

        _classes = new Dictionary<string, PrtaClass>(StringComparer.Ordinal);
        foreach (var cls in classes)
        {
            _classes[cls.Name] = cls;
        }

        _ports = new Dictionary<string, List<PrtaValue>>(StringComparer.Ordinal);
        foreach (var portId in portIds)
        {
            // 事件调用是一次「独立运行」但接着上一次的文档状态继续（15.9 第 3 条）：
            // 端口与计算变量按种子带入，指令预算与墙钟另起一份。
            _ports[portId] = seedPorts is not null && seedPorts.TryGetValue(portId, out var seeded)
                ? [.. seeded]
                : [];
        }

        _variables = seedVariables is not null
            ? new Dictionary<string, PrtaValue>(seedVariables, StringComparer.Ordinal)
            : new Dictionary<string, PrtaValue>(StringComparer.Ordinal);
    }

    /// <summary>端口的值序列（按 <c>EMIT</c> 顺序）。</summary>
    public IReadOnlyList<PrtaValue> PortValues(string portId) =>
        _ports.TryGetValue(portId, out var values) ? values : [];

    /// <summary>已声明的端口 id（文档声明顺序）。</summary>
    public IEnumerable<string> PortIds => _ports.Keys;

    /// <summary>本次块执行期间被 <c>EMIT</c> 写过的端口（失败回滚后据此判断「这块动过哪些端口」）。</summary>
    public IReadOnlySet<string> TouchedPorts => _touched;

    /// <summary>开始执行一个新块：清空「本块写过的端口」记录。</summary>
    public void BeginBlock() => _touched.Clear();

    /// <summary>把某端口的输出截回指定长度（失败块的半截输出回滚，见 <see cref="PrtaRunner"/>）。</summary>
    public void TruncatePort(string portId, int length)
    {
        if (_ports.TryGetValue(portId, out var values) && values.Count > length)
        {
            values.RemoveRange(length, values.Count - length);
        }
    }

    /// <summary>计算变量的最终值。</summary>
    public IReadOnlyDictionary<string, PrtaValue> Variables => _variables;

    /// <summary>端口值的可写副本（会话在事件调用后据此并入状态）。</summary>
    public Dictionary<string, List<PrtaValue>> PortSnapshot()
    {
        var result = new Dictionary<string, List<PrtaValue>>(StringComparer.Ordinal);
        foreach (var pair in _ports)
        {
            result[pair.Key] = [.. pair.Value];
        }

        return result;
    }

    /// <summary>计算变量的可写副本。</summary>
    public Dictionary<string, PrtaValue> VariableSnapshot() =>
        new(_variables, StringComparer.Ordinal);

    /// <summary>端口当前长度（失败回滚用：只记长度，不复制值）。</summary>
    public Dictionary<string, int> PortLengths()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in _ports)
        {
            result[pair.Key] = pair.Value.Count;
        }

        return result;
    }

    /// <summary>把每个端口的输出截回快照长度（失败块的半截输出回滚）。</summary>
    public void RestorePorts(IReadOnlyDictionary<string, int> snapshot)
    {
        foreach (var pair in snapshot)
        {
            TruncatePort(pair.Key, pair.Value);
        }
    }

    /// <summary>是否因 <c>HALT</c> 提前终止。</summary>
    public bool Halted => _halted;

    /// <summary>执行一个块（参数按签名顺序给出，缺省补 <c>null</c>）。</summary>
    public void Execute(BlockAnalysis analysis, IReadOnlyList<PrtaValue> args)
    {
        _line = 0;
        var frame = CreateFrame(analysis, args, 0);
        var statements = PrtaStatementBuilder.Build(analysis.Instructions);
        _ = RunStatements(statements, frame, 0, out _);
    }

    private PrtaFrame CreateFrame(BlockAnalysis analysis, IReadOnlyList<PrtaValue> args, int depth, PrtaInstance? receiver = null)
    {
        var frame = new PrtaFrame(RegisterCount, ParamCount, depth, _options)
        {
            Receiver = receiver,
        };
        for (var i = 0; i < args.Count && i < ParamCount; i++)
        {
            frame.Parameters[i] = args[i];
        }

        // 形参名与 VAR 声明都落在名变量表里：前者绑定到形参槽，后者取初始化器。
        foreach (var binding in analysis.ParamBindings)
        {
            frame.Locals[binding.Key] = binding.Value < args.Count
                ? args[binding.Value]
                : PrtaValue.Null;
        }

        // 方法体的 `this` 是接收者实例的只读绑定（16.6.1）：只读由静态校验保证
        // （`this` 作目的操作数报 E_LEX），运行时它就是那个实例本身。
        if (receiver is not null)
        {
            frame.Locals["this"] = PrtaValue.FromInstance(receiver);
        }

        foreach (var declaration in analysis.VarDeclarations)
        {
            frame.Locals[declaration.Name] = declaration.Init is { } init
                ? DecodeImmediate(init)
                : PrtaValue.Null;
        }

        return frame;
    }

    private PrtaFlowKind RunStatements(
        IReadOnlyList<PrtaStatement> body,
        PrtaFrame frame,
        int depth,
        out PrtaValue? result)
    {
        result = null;
        foreach (var statement in body)
        {
            var flow = RunStatement(statement, frame, depth, out var value);
            if (flow == PrtaFlowKind.Normal)
            {
                continue;
            }

            result = value;
            return flow;
        }

        return PrtaFlowKind.Normal;
    }

    private PrtaFlowKind RunStatement(
        PrtaStatement statement,
        PrtaFrame frame,
        int depth,
        out PrtaValue? result)
    {
        result = null;
        switch (statement.Kind)
        {
            case PrtaStatement.Shape.If:
                _line = statement.Instruction.Line;
                Step();
                return EvaluateCondition(statement.Instruction, frame)
                    ? RunStatements(statement.Body, frame, depth, out result)
                    : RunStatements(statement.ElseBody, frame, depth, out result);

            case PrtaStatement.Shape.While:
                return RunWhile(statement, frame, depth, out result);

            default:
                return RunSimple(statement.Instruction, frame, depth, out result);
        }
    }

    private PrtaFlowKind RunWhile(
        PrtaStatement statement,
        PrtaFrame frame,
        int depth,
        out PrtaValue? result)
    {
        result = null;
        while (true)
        {
            // 每次条件求值计 1 步（20.7：条件求值前携带计费钩子）。
            _line = statement.Instruction.Line;
            Step();
            if (!EvaluateCondition(statement.Instruction, frame))
            {
                return PrtaFlowKind.Normal;
            }

            var flow = RunStatements(statement.Body, frame, depth, out var value);
            if (flow == PrtaFlowKind.Break)
            {
                return PrtaFlowKind.Normal;
            }

            if (flow == PrtaFlowKind.Continue)
            {
                continue;
            }

            if (flow != PrtaFlowKind.Normal)
            {
                result = value;
                return flow;
            }
        }
    }

    private PrtaFlowKind RunSimple(
        ParsedInstruction instruction,
        PrtaFrame frame,
        int depth,
        out PrtaValue? result)
    {
        result = null;
        _line = instruction.Line;
        Step();
        switch (instruction.Opcode)
        {
            case "NOP":
                return PrtaFlowKind.Normal;
            case "HALT":
                _halted = true;
                return PrtaFlowKind.Halt;
            case "RETURN":
                result = Read(instruction, 0, frame);
                return PrtaFlowKind.Return;
            case "BREAK":
                return PrtaFlowKind.Break;
            case "CONTINUE":
                return PrtaFlowKind.Continue;
            case "CALL":
                RunCall(instruction, frame, depth);
                return PrtaFlowKind.Normal;
            default:
                ExecuteOperation(instruction, frame);
                return PrtaFlowKind.Normal;
        }
    }

    /// <summary>一条指令 = 一步；超预算或超时即 <c>E_RESOURCE</c>，不让循环把宿主拖住。</summary>
    private void Step()
    {
        _steps++;
        ChargeBudget();

        if (!_clock.IsRunning)
        {
            // 第 1 步是「进入解释器」的那一步：程序集加载 + JIT + 杀软扫描都算在它头上，
            // 这是宿主的固定成本，不是脚本的耗时（口径见 _clock 字段注释）。
            if (_steps <= 1)
            {
                return;
            }

            _clock.Start();
        }

        if (_clock.ElapsedMilliseconds > _options.TimeoutMs)
        {
            throw new PrtaRuntimeException(
                "E_RESOURCE",
                "执行超时（上限 " + _options.TimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 毫秒）");
        }
    }

    /// <summary>
    /// 追加计步：<c>MEM_COPY</c> 按复制的字节数计步（20.7.1），这一步走的是同一份预算，
    /// 因此大块搬运同样会被 18.1 的指令预算拦住。
    /// </summary>
    private void ChargeSteps(int extra)
    {
        if (extra <= 0)
        {
            return;
        }

        _steps += extra;
        ChargeBudget();
    }

    private void ChargeBudget()
    {
        if (_steps > _options.MaxSteps)
        {
            throw new PrtaRuntimeException(
                "E_RESOURCE",
                "指令预算耗尽（上限 " + _options.MaxSteps.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 步）");
        }
    }
}
