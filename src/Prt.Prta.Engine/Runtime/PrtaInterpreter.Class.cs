using System.Globalization;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 解释器的类与实例语义（13.13、20.7.3、16.6.1）：<c>NEW</c> / <c>GET</c> / <c>SET</c> 与成员调用。
/// <para>
/// 实例按**引用**共享：<c>MOV</c>、放进列表、作为接收者传入的都是同一个实例；
/// 因此这里从不复制实例，只在 <see cref="PrtaObjectRegistry"/> 里登记句柄（伪内存存 Object 时用）。
/// </para>
/// </summary>
internal sealed partial class PrtaInterpreter
{
    /// <summary><c>NEW</c> / <c>GET</c> / <c>SET</c> 的执行入口。</summary>
    private void ExecuteClass(ParsedInstruction instruction, PrtaFrame frame)
    {
        switch (instruction.Opcode)
        {
            case "NEW":
                ExecuteNew(instruction, frame);
                return;
            case "GET":
                ExecuteGet(instruction, frame);
                return;
            default:
                ExecuteSet(instruction, frame);
                return;
        }
    }

    private void ExecuteNew(ParsedInstruction instruction, PrtaFrame frame)
    {
        var name = RequireString(Read(instruction, 1, frame), "类名");
        if (!_classes.TryGetValue(name, out var cls))
        {
            throw new PrtaRuntimeException("E_SIGNATURE", "NEW 的类未在文档中声明：" + name);
        }

        if (_objects.Count >= _options.MaxInstances)
        {
            throw new PrtaRuntimeException(
                "E_RESOURCE",
                "活动实例数超过上限：" + _options.MaxInstances.ToString(CultureInfo.InvariantCulture));
        }

        var instance = new PrtaInstance(cls, frame.Depth);
        _objects.Register(instance);
        Write(instruction.Operands[0], frame, PrtaValue.FromInstance(instance));
    }

    private static void ExecuteGet(ParsedInstruction instruction, PrtaFrame frame)
    {
        var instance = RequireInstance(Read(instruction, 1, frame), "GET");
        var field = RequireField(instance, RequireString(Read(instruction, 2, frame), "字段名"), "GET");
        Write(instruction.Operands[0], frame, instance.Values[field.Name]);
    }

    private static void ExecuteSet(ParsedInstruction instruction, PrtaFrame frame)
    {
        var instance = RequireInstance(Read(instruction, 0, frame), "SET");
        var field = RequireField(instance, RequireString(Read(instruction, 1, frame), "字段名"), "SET");
        var value = Read(instruction, 2, frame);
        if (!PrtaField.Accepts(field.Type, value))
        {
            throw new PrtaRuntimeException(
                "E_TYPE",
                "字段「" + field.Name + "」声明为 " + field.Type + "，实际写入「" + value.TypeName() + "」");
        }

        instance.Values[field.Name] = value;
    }

    /// <summary><c>CALL @类名.方法名, rdst, 接收者, 实参…</c>（16.6.1）。</summary>
    private void RunMethodCall(ParsedInstruction instruction, PrtaFrame frame, int depth, string target)
    {
        if (depth >= _options.MaxRecursionDepth)
        {
            throw new PrtaRuntimeException(
                "E_RESOURCE",
                "调用深度超过上限：" + _options.MaxRecursionDepth.ToString(CultureInfo.InvariantCulture));
        }

        var dot = target.IndexOf('.', StringComparison.Ordinal);
        var className = target[..dot];
        var methodName = target[(dot + 1)..];
        if (!_classes.TryGetValue(className, out var cls))
        {
            throw new PrtaRuntimeException("E_SIGNATURE", "CALL 的类未在文档中声明：@" + target);
        }

        if (cls.FindMethod(methodName) is not { Analysis: { } analysis } method)
        {
            throw new PrtaRuntimeException("E_SIGNATURE", "CALL 的方法未在类中声明：@" + target);
        }

        // 第 1 个实参恒为接收者（16.6.1），它必须在类型上属于发起调用的类。
        if (instruction.Operands.Count < 3)
        {
            throw new PrtaRuntimeException("E_SIGNATURE", "CALL @" + target + " 缺少接收者实例。");
        }

        var receiver = RequireInstance(Read(instruction, 2, frame), "方法调用的接收者");
        if (!ReferenceEquals(receiver.Class, cls))
        {
            throw new PrtaRuntimeException(
                "E_CLASS",
                "接收者不是「" + cls.Name + "」的实例，实际为「" + receiver.Class.Name + "」");
        }

        var args = new List<PrtaValue>(Math.Max(0, instruction.Operands.Count - 3));
        for (var i = 3; i < instruction.Operands.Count; i++)
        {
            args.Add(ReadOperand(instruction.Operands[i], frame));
        }

        if (args.Count != method.Parameters.Count)
        {
            throw new PrtaRuntimeException(
                "E_SIGNATURE",
                "CALL @" + target + " 实参个数 "
                + args.Count.ToString(CultureInfo.InvariantCulture) + " ≠ 形参个数 "
                + method.Parameters.Count.ToString(CultureInfo.InvariantCulture) + "。");
        }

        var callee = CreateFrame(analysis, args, depth + 1, receiver);
        var flow = RunStatements(PrtaStatementBuilder.Build(analysis.Instructions), callee, depth + 1, out var result);

        // 16.6.1：方法无 RETURN 时 rdst 保持原值——不是写 null。
        if (flow == PrtaFlowKind.Return)
        {
            Write(instruction.Operands[1], frame, result ?? PrtaValue.Null);
        }
    }

    private static PrtaInstance RequireInstance(PrtaValue value, string role) =>
        value is { Kind: PrtaValueKind.Object, Instance: { } instance }
            ? instance
            : throw new PrtaRuntimeException("E_CLASS", role + "必须是实例（Object），实际为「" + value.TypeName() + "」");

    private static PrtaField RequireField(PrtaInstance instance, string fieldName, string role) =>
        instance.Class.FindField(fieldName)
        ?? throw new PrtaRuntimeException(
            "E_CLASS",
            role + "：类「" + instance.Class.Name + "」没有字段「" + fieldName + "」");
}
