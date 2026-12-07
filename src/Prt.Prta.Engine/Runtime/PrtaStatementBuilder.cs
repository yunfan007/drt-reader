using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 把平铺的指令表折成 <see cref="PrtaStatement"/> 树。
/// <para>
/// 静态校验已保证配对（<c>CheckControlFlow</c>），所以这里对「多余的 ENDIF / 缺 ENDWHILE」
/// 只作**收敛**处理：遇到无法配对的结束符就忽略并停止本层，而不是抛异常——
/// 解释器不该因为一份坏文档而把宿主拖下来；坏文档的报错责任在生成前的静态阶段。
/// </para>
/// <para>
/// **IF 的 then 分支必须同时以 <c>ELSE</c> 与 <c>ENDIF</c> 为界**：只认 <c>ELSE</c> 的话，
/// 没有 <c>ELSE</c> 的 IF 会把 <c>ENDIF</c> 及之后的全部语句吞进 then 分支，
/// 于是 <c>ENDIF</c> 被当普通指令执行、块尾的 <c>EMIT</c> 永远不跑（曾经的实测缺陷）。
/// </para>
/// </summary>
internal static class PrtaStatementBuilder
{
    /// <summary>构建整块语句树。</summary>
    public static IReadOnlyList<PrtaStatement> Build(IReadOnlyList<ParsedInstruction> instructions)
    {
        var index = 0;
        return ParseSequence(instructions, ref index, null, null);
    }

    /// <summary>解析一段语句序列；命中任一结束指令即停（不消费该指令）。</summary>
    private static List<PrtaStatement> ParseSequence(
        IReadOnlyList<ParsedInstruction> instructions,
        ref int index,
        string? stopAt,
        string? alsoStopAt)
    {
        var result = new List<PrtaStatement>();
        while (index < instructions.Count)
        {
            var instruction = instructions[index];
            if (IsStop(instruction.Opcode, stopAt) || IsStop(instruction.Opcode, alsoStopAt))
            {
                return result;
            }

            if (instruction.Opcode == "IF")
            {
                result.Add(ParseIf(instructions, ref index));
                continue;
            }

            if (instruction.Opcode == "WHILE")
            {
                result.Add(ParseWhile(instructions, ref index));
                continue;
            }

            index++;
            result.Add(new PrtaStatement { Kind = PrtaStatement.Shape.Simple, Instruction = instruction });
        }

        return result;
    }

    private static bool IsStop(string opcode, string? stopAt) =>
        stopAt is not null && string.Equals(opcode, stopAt, StringComparison.Ordinal);

    private static PrtaStatement ParseIf(IReadOnlyList<ParsedInstruction> instructions, ref int index)
    {
        var condition = instructions[index++];
        var then = ParseSequence(instructions, ref index, "ELSE", "ENDIF");
        IReadOnlyList<PrtaStatement> otherwise = [];
        if (index < instructions.Count && instructions[index].Opcode == "ELSE")
        {
            index++;
            otherwise = ParseSequence(instructions, ref index, "ENDIF", null);
        }

        if (index < instructions.Count && instructions[index].Opcode == "ENDIF")
        {
            index++;
        }

        return new PrtaStatement
        {
            Kind = PrtaStatement.Shape.If,
            Instruction = condition,
            Body = then,
            ElseBody = otherwise,
        };
    }

    private static PrtaStatement ParseWhile(IReadOnlyList<ParsedInstruction> instructions, ref int index)
    {
        var condition = instructions[index++];
        var body = ParseSequence(instructions, ref index, "ENDWHILE", null);
        if (index < instructions.Count && instructions[index].Opcode == "ENDWHILE")
        {
            index++;
        }

        return new PrtaStatement
        {
            Kind = PrtaStatement.Shape.While,
            Instruction = condition,
            Body = body,
        };
    }
}
