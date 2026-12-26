using System.Globalization;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 解释器的指令语义部分（14.2–14.10）：操作数读写、算术、容器、堆栈、端口与计算变量。
/// <para>
/// 每一条分支都对应标准里的一行模板（附录 D.2），因此这里刻意保持「一指令一段」的直白写法：
/// 把语义藏进通用 helper 会让「这条指令到底改了什么」变得不可审。
/// </para>
/// </summary>
internal sealed partial class PrtaInterpreter
{
    /// <summary>按关系操作数求值条件（<c>IF</c> / <c>WHILE</c>）。</summary>
    private static bool EvaluateCondition(ParsedInstruction instruction, PrtaFrame frame)
    {
        var operands = instruction.Operands;
        if (operands.Count < 3)
        {
            throw new PrtaRuntimeException("E_LEX", "条件指令缺少操作数");
        }

        var left = ReadOperand(operands[0], frame);
        var right = ReadOperand(operands[2], frame);
        var relation = operands[1].Text;
        return relation switch
        {
            "==" => PrtaArithmetic.Equal(left, right),
            "!=" => !PrtaArithmetic.Equal(left, right),
            "<" => PrtaArithmetic.Compare(left, right) < 0,
            "<=" => PrtaArithmetic.Compare(left, right) <= 0,
            ">" => PrtaArithmetic.Compare(left, right) > 0,
            ">=" => PrtaArithmetic.Compare(left, right) >= 0,
            _ => throw new PrtaRuntimeException("E_LEX", "未知的关系运算符：" + relation),
        };
    }

    private void ExecuteOperation(ParsedInstruction instruction, PrtaFrame frame)
    {
        // 白名单函数指令（12.2，v5.0：函数名大写即操作码）：第一操作数是目的，其余按序为实参。
        if (instruction.FuncName is { } builtin)
        {
            ExecuteBuiltin(instruction, builtin, frame);
            return;
        }

        var op = instruction.Opcode;
        switch (op)
        {
            case "LOAD":
            case "MOV":
                Write(instruction.Operands[0], frame, Read(instruction, 1, frame));
                return;
            case "ADD":
            case "SUB":
            case "MUL":
            case "DIV":
            case "MOD":
                ExecuteArithmetic(instruction, frame);
                return;
            case "NEG":
                Write(instruction.Operands[0], frame, PrtaArithmetic.Negate(Read(instruction, 1, frame)));
                return;
            case "AND":
                ExecuteLogical(instruction, frame, isAnd: true);
                return;
            case "OR":
                ExecuteLogical(instruction, frame, isAnd: false);
                return;
            case "NOT":
                Write(instruction.Operands[0], frame,
                    PrtaValue.FromBoolean(!Read(instruction, 1, frame).IsTruthy()));
                return;
            default:
                ExecuteContainerOrIo(instruction, frame);
                return;
        }
    }

    private static void ExecuteArithmetic(ParsedInstruction instruction, PrtaFrame frame)
    {
        var left = Read(instruction, 1, frame);
        var right = Read(instruction, 2, frame);
        var value = instruction.Opcode switch
        {
            "ADD" => PrtaArithmetic.Add(left, right),
            "SUB" => PrtaArithmetic.Subtract(left, right),
            "MUL" => PrtaArithmetic.Multiply(left, right),
            "DIV" => PrtaArithmetic.Divide(left, right),
            _ => PrtaArithmetic.Modulo(left, right),
        };

        Write(instruction.Operands[0], frame, value);
    }

    /// <summary><c>AND</c> / <c>OR</c> 取原值而非布尔（14.4）：<c>AND rd, ra, rb</c> = truthy(ra) ? rb : ra。</summary>
    private static void ExecuteLogical(ParsedInstruction instruction, PrtaFrame frame, bool isAnd)
    {
        var left = Read(instruction, 1, frame);
        var truthy = left.IsTruthy();
        var value = isAnd
            ? truthy ? Read(instruction, 2, frame) : left
            : truthy ? left : Read(instruction, 2, frame);
        Write(instruction.Operands[0], frame, value);
    }

    private void ExecuteContainerOrIo(ParsedInstruction instruction, PrtaFrame frame)
    {
        switch (instruction.Opcode)
        {
            case "LIST_NEW":
                Write(instruction.Operands[0], frame, PrtaValue.NewList());
                return;
            case "LIST_LEN":
                Write(instruction.Operands[0], frame,
                    PrtaValue.FromInteger(RequireList(Read(instruction, 1, frame)).Count));
                return;
            case "LIST_GET":
                ExecuteListGet(instruction, frame);
                return;
            case "LIST_PUSH":
                ExecuteListPush(instruction, frame);
                return;
            case "MAP_NEW":
                Write(instruction.Operands[0], frame, PrtaValue.NewMap());
                return;
            case "MAP_GET":
                ExecuteMapGet(instruction, frame);
                return;
            case "MAP_SET":
                ExecuteMapSet(instruction, frame);
                return;
            case "MAP_KEYS":
                ExecuteMapProjection(instruction, frame, keys: true);
                return;
            case "MAP_VALUES":
                ExecuteMapProjection(instruction, frame, keys: false);
                return;
            case "PUSH":
                ExecutePush(instruction, frame);
                return;
            case "POP":
                ExecutePop(instruction, frame);
                return;
            case "EMIT":
                ExecuteEmit(instruction, frame);
                return;
            case "LOADVAR":
                ExecuteLoadVariable(instruction, frame);
                return;
            case "LOADPORT":
                ExecuteLoadPort(instruction, frame);
                return;
            case "LOADMETA":
                ExecuteLoadMeta(instruction, frame);
                return;
            case "NEW" or "GET" or "SET":
                ExecuteClass(instruction, frame);
                return;
            default:
                if (IsMemoryOpcode(instruction.Opcode))
                {
                    ExecuteMemory(instruction, frame);
                    return;
                }

                throw new PrtaRuntimeException(
                    "E_RESOURCE",
                    "本实现的运行时不提供指令「" + instruction.Opcode + "」（能力边界见符合性声明）");
        }
    }

    private static void ExecuteListGet(ParsedInstruction instruction, PrtaFrame frame)
    {
        var items = RequireList(Read(instruction, 1, frame));
        var index = Read(instruction, 2, frame);
        if (index.Kind != PrtaValueKind.Integer)
        {
            throw new PrtaRuntimeException("E_TYPE", "列表下标必须是 Integer，实际为「" + index.TypeName() + "」");
        }

        if (index.Integer < 0 || index.Integer >= items.Count)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "列表下标越界：" + index.Integer.ToString(CultureInfo.InvariantCulture));
        }

        Write(instruction.Operands[0], frame, items[(int)index.Integer]);
    }

    private void ExecuteListPush(ParsedInstruction instruction, PrtaFrame frame)
    {
        var items = RequireList(Read(instruction, 0, frame));
        if (items.Count >= _options.MaxListItems)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "列表长度超过上限：" + _options.MaxListItems.ToString(CultureInfo.InvariantCulture));
        }

        items.Add(Read(instruction, 1, frame));
    }

    private static void ExecuteMapGet(ParsedInstruction instruction, PrtaFrame frame)
    {
        var entries = RequireMap(Read(instruction, 1, frame));
        var key = RequireString(Read(instruction, 2, frame), "映射键");
        Write(instruction.Operands[0], frame,
            entries.TryGetValue(key, out var value) ? value : PrtaValue.Null);
    }

    private static void ExecuteMapSet(ParsedInstruction instruction, PrtaFrame frame)
    {
        var entries = RequireMap(Read(instruction, 0, frame));
        var key = RequireString(Read(instruction, 1, frame), "映射键");
        entries[key] = Read(instruction, 2, frame);
    }

    private static void ExecuteMapProjection(ParsedInstruction instruction, PrtaFrame frame, bool keys)
    {
        var entries = RequireMap(Read(instruction, 1, frame));
        var list = PrtaValue.NewList();
        foreach (var pair in entries)
        {
            list.Items!.Add(keys ? PrtaValue.FromString(pair.Key) : pair.Value);
        }

        Write(instruction.Operands[0], frame, list);
    }

    private void ExecutePush(ParsedInstruction instruction, PrtaFrame frame)
    {
        if (frame.Stack.Count >= _options.MaxStackDepth)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "堆栈槽深度超过上限：" + _options.MaxStackDepth.ToString(CultureInfo.InvariantCulture));
        }

        frame.Stack.Add(Read(instruction, 0, frame));
    }

    private static void ExecutePop(ParsedInstruction instruction, PrtaFrame frame)
    {
        if (frame.Stack.Count == 0)
        {
            throw new PrtaRuntimeException("E_STACK", "堆栈为空");
        }

        var index = frame.Stack.Count - 1;
        var value = frame.Stack[index];
        frame.Stack.RemoveAt(index);
        Write(instruction.Operands[0], frame, value);
    }

    /// <summary>
    /// <c>EMIT</c>：写入端口输出序列或计算变量（14.8）。跨块写序、端口存在性已由静态校验拦过，
    /// 这里只负责累积；运行成功后才由文档层一次性回写（4.5 的两步交付）。
    /// </summary>
    private void ExecuteEmit(ParsedInstruction instruction, PrtaFrame frame)
    {
        var destination = instruction.Operands[0];
        var value = Read(instruction, 1, frame);
        if (destination.Kind == OperandKind.PortRef)
        {
            var portId = destination.Detail!;
            if (!_ports.TryGetValue(portId, out var values))
            {
                throw new PrtaRuntimeException("E_OUTPUT", "端口 @ " + portId + " 未在文档中声明");
            }

            if (values.Count >= _options.MaxPortItems)
            {
                throw new PrtaRuntimeException("E_RESOURCE", "端口输出序列超过上限：" + _options.MaxPortItems.ToString(CultureInfo.InvariantCulture));
            }

            values.Add(value);
            _touched.Add(portId);
            return;
        }

        _variables[destination.Detail!] = value;
    }

    private void ExecuteLoadVariable(ParsedInstruction instruction, PrtaFrame frame)
    {
        var name = instruction.Operands[1].Detail!;
        Write(instruction.Operands[0], frame,
            _variables.TryGetValue(name, out var value) ? value : PrtaValue.Null);
    }

    /// <summary><c>LOADPORT</c> 读工作副本（15.5）：0 项 → 空列表、1 项 → 该值本身、多项 → 列表副本。</summary>
    private void ExecuteLoadPort(ParsedInstruction instruction, PrtaFrame frame)
    {
        var portId = instruction.Operands[1].Detail!;
        var values = PortValues(portId);
        PrtaValue result;
        if (values.Count == 0)
        {
            result = PrtaValue.NewList();
        }
        else if (values.Count == 1)
        {
            result = values[0];
        }
        else
        {
            result = PrtaValue.NewList();
            result.Items!.AddRange(values);
        }

        Write(instruction.Operands[0], frame, result);
    }

    /// <summary><c>LOADMETA</c> 读编译期元信息快照（14.9）；缺键或未注入一律得 <c>null</c>。</summary>
    private void ExecuteLoadMeta(ParsedInstruction instruction, PrtaFrame frame)
    {
        var path = RequireString(DecodeImmediate(instruction.Operands[1]), "LOADMETA 的源路径");
        Write(instruction.Operands[0], frame, _meta.Resolve(path));
    }

    /// <summary><c>CALL @id, rdst, 实参…</c>：在同一份文档执行上下文里调用另一个运行块。</summary>
    private void RunCall(ParsedInstruction instruction, PrtaFrame frame, int depth)
    {
        if (depth >= _options.MaxRecursionDepth)
        {
            throw new PrtaRuntimeException(
                "E_RESOURCE",
                "调用深度超过上限：" + _options.MaxRecursionDepth.ToString(CultureInfo.InvariantCulture));
        }

        var targetId = instruction.Operands[0].Detail!;

        // 成员调用（16.6.1）：目标名写作 `类名.方法名`，第一个实参是接收者。
        if (targetId.Contains('.', StringComparison.Ordinal))
        {
            RunMethodCall(instruction, frame, depth, targetId);
            return;
        }

        if (!_blocks.TryGetValue(targetId, out var target))
        {
            throw new PrtaRuntimeException("E_OUTPUT", "调用目标不存在：" + targetId);
        }

        var args = new List<PrtaValue>(Math.Max(0, instruction.Operands.Count - 2));
        for (var i = 2; i < instruction.Operands.Count; i++)
        {
            args.Add(ReadOperand(instruction.Operands[i], frame));
        }

        var callee = CreateFrame(target, args, depth + 1);
        var statements = PrtaStatementBuilder.Build(target.Instructions);
        var flow = RunStatements(statements, callee, depth + 1, out var result);
        Write(instruction.Operands[1], frame, flow == PrtaFlowKind.Return ? result ?? PrtaValue.Null : PrtaValue.Null);
    }

    /// <summary>
    /// 执行一条白名单函数指令：<c>UPPER r0, s</c> 把 <c>upper(s)</c> 写进 <c>r0</c>。
    /// 函数本体见 <see cref="PrtaBuiltins"/>（附录 B 的逐条实现）。
    /// </summary>
    private static void ExecuteBuiltin(ParsedInstruction instruction, string functionName, PrtaFrame frame)
    {
        var operands = instruction.Operands;
        var args = new List<PrtaValue>(Math.Max(0, operands.Count - 1));
        for (var i = 1; i < operands.Count; i++)
        {
            args.Add(ReadOperand(operands[i], frame));
        }

        Write(operands[0], frame, PrtaBuiltins.Invoke(functionName, args));
    }

    private static PrtaValue Read(ParsedInstruction instruction, int index, PrtaFrame frame)
    {
        if (index >= instruction.Operands.Count)
        {
            throw new PrtaRuntimeException("E_LEX", "指令「" + instruction.Opcode + "」缺少第 " + (index + 1).ToString(CultureInfo.InvariantCulture) + " 个操作数");
        }

        return ReadOperand(instruction.Operands[index], frame);
    }

    private static PrtaValue ReadOperand(Operand operand, PrtaFrame frame)
    {
        switch (operand.Kind)
        {
            case OperandKind.Register:
                return frame.Registers[ParseIndex(operand)];
            case OperandKind.ParamSlot:
                return frame.Parameters[ParseIndex(operand)];
            case OperandKind.Named:
                // 方法体内按字段名直接读写本类字段（13.13）：名变量表优先，其次是接收者的字段。
                if (frame.Locals.TryGetValue(operand.Detail!, out var local))
                {
                    return local;
                }

                return frame.Receiver is { } receiver
                       && receiver.Class.FindField(operand.Detail!) is { } field
                    ? receiver.Values[field.Name]
                    : PrtaValue.Null;
            case OperandKind.Immediate:
                return DecodeImmediate(operand);
            default:
                throw new PrtaRuntimeException("E_LEX", "操作数不能作为值读取：" + operand.Text);
        }
    }

    private static void Write(Operand operand, PrtaFrame frame, PrtaValue value)
    {
        switch (operand.Kind)
        {
            case OperandKind.Register:
                frame.Registers[ParseIndex(operand)] = value;
                return;
            case OperandKind.ParamSlot:
                frame.Parameters[ParseIndex(operand)] = value;
                return;
            case OperandKind.Named:
                if (!frame.Locals.ContainsKey(operand.Detail!)
                    && frame.Receiver is { } receiver
                    && receiver.Class.FindField(operand.Detail!) is { } field)
                {
                    receiver.Values[field.Name] = value;
                    return;
                }

                frame.Locals[operand.Detail!] = value;
                return;
            default:
                throw new PrtaRuntimeException("E_LEX", "操作数不能作为写入目标：" + operand.Text);
        }
    }

    private static int ParseIndex(Operand operand) =>
        int.TryParse(operand.Detail ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? index
            : throw new PrtaRuntimeException("E_TYPE", "索引不是合法整数：" + operand.Detail);

    private static List<PrtaValue> RequireList(PrtaValue value) => value.Kind == PrtaValueKind.List && value.Items is { } items
        ? items
        : throw new PrtaRuntimeException("E_TYPE", "需要 List，实际为「" + value.TypeName() + "」");

    private static SortedDictionary<string, PrtaValue> RequireMap(PrtaValue value) =>
        value.Kind == PrtaValueKind.Map && value.Entries is { } entries
            ? entries
            : throw new PrtaRuntimeException("E_TYPE", "需要 Map，实际为「" + value.TypeName() + "」");

    private static string RequireString(PrtaValue value, string role) => value.Kind == PrtaValueKind.String
        ? value.Text ?? string.Empty
        : throw new PrtaRuntimeException("E_TYPE", role + "必须是 String，实际为「" + value.TypeName() + "」");
}
