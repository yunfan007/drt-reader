using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

internal static partial class PrtaAnalyzer
{
    /// <summary>LIST_* / MAP_* 的读取类指令（新建、取长度、取元素）。</summary>
    private static void AnalyzeCollectionReadInstruction(ParsedInstruction instruction, PrtaBlock block, HashSet<string> declared, List<PrtaDiagnostic> diagnostics)
    {
        var op = instruction.Opcode;
        var line = instruction.Line;
        var operands = instruction.Operands;

        switch (op)
        {
            case "LIST_NEW" or "MAP_NEW":
                RequireOperandCount(operands, 1, op, block.Id, line, diagnostics);
                if (operands.Count == 1)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                }

                break;
            case "LIST_LEN" or "MAP_KEYS" or "MAP_VALUES":
                RequireOperandCount(operands, 2, op, block.Id, line, diagnostics);
                if (operands.Count == 2)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: false);
                }

                break;
            case "LIST_GET" or "MAP_GET":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: false);
                    RequireReadable(operands[2], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                break;
        }
    }

    /// <summary>LIST_PUSH / MAP_SET 的写入类指令。</summary>
    private static void AnalyzeCollectionWriteInstruction(ParsedInstruction instruction, PrtaBlock block, HashSet<string> declared, List<PrtaDiagnostic> diagnostics)
    {
        var op = instruction.Opcode;
        var line = instruction.Line;
        var operands = instruction.Operands;

        switch (op)
        {
            case "LIST_PUSH" or "MAP_SET":
            {
                var expected = op == "LIST_PUSH" ? 2 : 3;
                RequireOperandCount(operands, expected, op, block.Id, line, diagnostics);
                if (operands.Count >= 1)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                }

                for (var i = 1; i < operands.Count; i++)
                {
                    RequireReadable(operands[i], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                break;
            }
        }
    }

    /// <summary>EMIT 的去向前缀与（启用端口校验时）目标端口可写性。</summary>
    private static void AnalyzeEmitInstruction(ParsedInstruction instruction, PrtaBlock block, Dictionary<string, PrtaBlock> blockById, PrtaCompileOptions options, HashSet<string> declared, List<PrtaDiagnostic> diagnostics)
    {
        var op = instruction.Opcode;
        var line = instruction.Line;
        var operands = instruction.Operands;

        switch (op)
        {
            case "EMIT":
            {
                if (operands.Count != 2)
                {
                    diagnostics.Add(new PrtaDiagnostic("E_LEX", block.Id, line, "EMIT 需要恰好两个操作数：去向 与 值。"));
                    break;
                }

                var dest = operands[0];
                if (dest.Kind is not (OperandKind.PortRef or OperandKind.VarRef))
                {
                    diagnostics.Add(new PrtaDiagnostic("E_LEX", block.Id, line, "EMIT 的去向必须带 @（端口）或 $（变量）前缀：" + dest.Text));
                    break;
                }

                RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                if (options.ValidatePorts && dest.Kind == OperandKind.PortRef)
                {
                    var portId = dest.Detail!;
                    if (!IsReadablePort(portId, block, blockById))
                    {
                        diagnostics.Add(new PrtaDiagnostic("E_OUTPUT", block.Id, line, "EMIT 的目标端口不存在或文档顺序晚于本块：@" + portId));
                    }
                }

                break;
            }
        }
    }

    private static bool IsReadablePort(string portId, PrtaBlock current, Dictionary<string, PrtaBlock> blockById)
    {
        if (!blockById.TryGetValue(portId, out var target))
        {
            return false;
        }

        if (!string.Equals(target.BlockType, "prtopt", StringComparison.Ordinal))
        {
            return false;
        }

        return target.DocumentIndex <= current.DocumentIndex;
    }
}
