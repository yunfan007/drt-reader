using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 静态校验：伪内存 / 指针 / 内存池 / 类实例各族（13.12、13.13、20.7.1–20.7.3）。
/// <para>
/// 这里只做**形态**校验——操作数个数、目的操作数可写、立即数位置是否正确。地址是否越界、
/// 字段是否存在这类事实要等运行时才知道（<c>E_MEM</c> / <c>E_CLASS</c>），静态阶段不猜。
/// 唯一的例外是 <c>MEM_ALLOC</c> 的对齐量与 <c>NEW</c>/<c>GET</c>/<c>SET</c> 的类名、字段名：
/// 标准明确要求它们必须是立即数字面量，因此能在这一步拦住写错的位置。
/// </para>
/// </summary>
internal static partial class PrtaAnalyzer
{
    /// <summary>伪内存与内存池指令的静态校验。</summary>
    private static void AnalyzeMemoryInstruction(
        ParsedInstruction instruction,
        PrtaBlock block,
        HashSet<string> declared,
        List<PrtaDiagnostic> diagnostics)
    {
        var op = instruction.Opcode;
        var line = instruction.Line;
        var operands = instruction.Operands;
        if (AnalyzeMemoryBlockOp(op, operands, block, declared, line, diagnostics)
            || AnalyzePoolOp(op, operands, block, declared, line, diagnostics)
            || AnalyzeMemoryAccessOp(op, operands, block, declared, line, diagnostics))
        {
            return;
        }

        AnalyzeMemoryTransferOp(op, operands, block, declared, line, diagnostics);
    }

    /// <summary>建块、释放、长度、指针转整数（20.7.1）。</summary>
    private static bool AnalyzeMemoryBlockOp(
        string op,
        IReadOnlyList<Operand> operands,
        PrtaBlock block,
        HashSet<string> declared,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        switch (op)
        {
            case "MEM_ALLOC":
                if (!RequireOperandRange(operands, 2, 3, op, block.Id, line, diagnostics))
                {
                    return true;
                }

                RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                if (operands.Count == 3)
                {
                    RequireAlignOperand(operands[2], block.Id, line, diagnostics);
                }

                return true;
            case "MEM_FREE" or "POOL_RESET":
                RequireOperandCount(operands, 1, op, block.Id, line, diagnostics);
                if (operands.Count == 1)
                {
                    RequireReadable(operands[0], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            case "MEM_LEN" or "POOL_LEN" or "PTR_TO_INT":
                RequireOperandCount(operands, 2, op, block.Id, line, diagnostics);
                if (operands.Count == 2)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>内存池三件套：建池、分配、归还（18.1 的池容量）。</summary>
    private static bool AnalyzePoolOp(
        string op,
        IReadOnlyList<Operand> operands,
        PrtaBlock block,
        HashSet<string> declared,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        switch (op)
        {
            case "POOL_FREE":
                RequireOperandCount(operands, 2, op, block.Id, line, diagnostics);
                if (operands.Count == 2)
                {
                    RequireReadable(operands[0], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            case "POOL_NEW":
                RequireOperandCount(operands, 2, op, block.Id, line, diagnostics);
                if (operands.Count == 2)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            case "POOL_ALLOC":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireReadable(operands[2], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>按宽度读写（20.7.2）。</summary>
    private static bool AnalyzeMemoryAccessOp(
        string op,
        IReadOnlyList<Operand> operands,
        PrtaBlock block,
        HashSet<string> declared,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        switch (op)
        {
            case "MEM_STORE_B" or "MEM_STORE" or "MEM_STORE_I8" or "MEM_STORE_I16" or "MEM_STORE_I32"
                or "MEM_STORE_I64":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                RequireAllReadable(operands, declared, block.Id, line, diagnostics);
                return true;
            case "MEM_LOAD_B" or "MEM_LOAD" or "MEM_LOAD_I8" or "MEM_LOAD_I16" or "MEM_LOAD_I32"
                or "MEM_LOAD_I64" or "MEM_LOAD_U8" or "MEM_LOAD_U16" or "MEM_LOAD_U32":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireReadable(operands[2], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>整块复制与指针算术（20.7.2 的地址参考表）。</summary>
    private static void AnalyzeMemoryTransferOp(
        string op,
        IReadOnlyList<Operand> operands,
        PrtaBlock block,
        HashSet<string> declared,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        switch (op)
        {
            case "MEM_COPY":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                RequireAllReadable(operands, declared, block.Id, line, diagnostics);
                return;
            case "PTR_ADD" or "PTR_SUB" or "PTR_DIFF" or "PTR_CMP":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireReadable(operands[2], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return;
        }
    }

    /// <summary>
    /// <c>MEM_ALLOC</c> 的对齐量：20.7.1 只接受立即数 1、2、4、…、1024。
    /// 写成寄存器或变量一律按 <c>E_NUM</c> 报——数值要等运行时的形式本来就不合法。
    /// </summary>
    private static void RequireAlignOperand(
        Operand operand,
        string blockId,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        if (operand.Kind != OperandKind.Immediate)
        {
            diagnostics.Add(new PrtaDiagnostic("E_NUM", blockId, line,
                "MEM_ALLOC 的对齐量只能是立即数 1、2、4、…、1024，实际为：" + operand.Text));
            return;
        }

        if (!int.TryParse(operand.Detail, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var align)
            || align < 1
            || align > PrtaLayout.AlignMax
            || (align & (align - 1)) != 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_NUM", blockId, line,
                "MEM_ALLOC 的对齐量必须是 1、2、4、…、1024 之一，实际为：" + operand.Text));
        }
    }

    /// <summary>类与实例指令（13.13、20.7.3）的形态校验。</summary>
    private static void AnalyzeClassInstruction(
        ParsedInstruction instruction,
        PrtaBlock block,
        HashSet<string> declared,
        List<PrtaDiagnostic> diagnostics)
    {
        var op = instruction.Opcode;
        var line = instruction.Line;
        var operands = instruction.Operands;
        switch (op)
        {
            case "NEW":
                RequireOperandCount(operands, 2, op, block.Id, line, diagnostics);
                if (operands.Count == 2)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireClassName(operands[1], op, block.Id, line, diagnostics);
                }

                return;
            case "GET":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireWritableDest(operands[0], declared, block.Id, line, diagnostics);
                    RequireReadable(operands[1], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireFieldName(operands[2], op, block.Id, line, diagnostics);
                }

                return;
            case "SET":
                RequireOperandCount(operands, 3, op, block.Id, line, diagnostics);
                if (operands.Count == 3)
                {
                    RequireReadable(operands[0], declared, block.Id, line, diagnostics, allowImmediate: true);
                    RequireFieldName(operands[1], op, block.Id, line, diagnostics);
                    RequireReadable(operands[2], declared, block.Id, line, diagnostics, allowImmediate: true);
                }

                return;
        }
    }

    private static void RequireClassName(
        Operand operand,
        string op,
        string blockId,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        if (!IsStringLiteral(operand))
        {
            diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, line,
                op + " 的类名必须是带引号的字符串字面量，实际为：" + operand.Text));
        }
    }

    private static void RequireFieldName(
        Operand operand,
        string op,
        string blockId,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        if (!IsStringLiteral(operand))
        {
            diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, line,
                op + " 的字段名必须是带引号的字符串字面量，实际为：" + operand.Text));
        }
    }

    private static bool IsStringLiteral(Operand operand) =>
        operand.Kind == OperandKind.Immediate && operand.Text.Length >= 2 && operand.Text[0] == '"';

    private static void RequireAllReadable(
        IReadOnlyList<Operand> operands,
        HashSet<string> declared,
        string blockId,
        int line,
        List<PrtaDiagnostic> diagnostics)
    {
        foreach (var operand in operands)
        {
            RequireReadable(operand, declared, blockId, line, diagnostics, allowImmediate: true);
        }
    }
}