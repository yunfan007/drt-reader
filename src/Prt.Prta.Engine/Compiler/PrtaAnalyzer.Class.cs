using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 静态校验：自定义类的声明、方法体与调用（13.13、15.13.3、16.6.1）。
/// <para>
/// 方法体与运行块**同构**：同一套解析、同一套逐指令校验，差别只在名变量表里多出
/// <c>this</c> 与全部字段名（13.13「方法可读写本类的字段」）。类名、方法名、字段名这些
/// 需要「全文档都在手上」才能判的事实（重名、CALL 目标是否存在），放到
/// <see cref="LinkClassInstructions"/> 里统一过一次。
/// </para>
/// </summary>
internal static partial class PrtaAnalyzer
{
    /// <summary>解析类声明并分析其方法体；返回按声明顺序排列的类表。</summary>
    public static List<PrtaClass> AnalyzeClasses(
        IReadOnlyList<PrtaClassSource> sources,
        IReadOnlySet<string> takenNames,
        IReadOnlyDictionary<string, string> functions,
        PrtaCompileOptions options,
        Dictionary<string, PrtaBlock> blockById,
        List<PrtaDiagnostic> diagnostics)
    {
        var classes = new List<PrtaClass>(sources.Count);
        var used = new HashSet<string>(takenNames, StringComparer.Ordinal);
        foreach (var source in sources)
        {
            if (PrtaClassParser.Parse(source, used, functions, diagnostics) is not { } cls)
            {
                continue;
            }

            used.Add(cls.Name);
            classes.Add(cls);
            foreach (var method in cls.Methods)
            {
                AnalyzeMethod(cls, method, blockById, options, functions, diagnostics);
            }
        }

        return classes;
    }

    /// <summary>分析一个方法体：形参、<c>this</c>、字段名进名变量表，其余按运行块逐条校验。</summary>
    private static void AnalyzeMethod(
        PrtaClass cls,
        PrtaMethod method,
        Dictionary<string, PrtaBlock> blockById,
        PrtaCompileOptions options,
        IReadOnlyDictionary<string, string> functions,
        List<PrtaDiagnostic> diagnostics)
    {
        var id = cls.Name + "." + method.Name;
        var block = new PrtaBlock(id, null, "method", new Dictionary<string, string>(StringComparer.Ordinal), 0, string.Join('\n', method.BodyLines));
        var signature = new PrtaSignature(
            null,
            [.. method.Parameters.Select(p => new PrtaParam(p, null))],
            null);

        var instructions = PrtaParser.ParseBody(block.Body, id, functions, diagnostics);
        var paramBindings = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < method.Parameters.Count; i++)
        {
            paramBindings[method.Parameters[i]] = i;
        }

        var declared = new HashSet<string>(paramBindings.Keys, StringComparer.Ordinal)
        {
            "this",
        };
        foreach (var field in cls.Fields)
        {
            declared.Add(field.Name);
        }

        var executable = new List<ParsedInstruction>(instructions.Count);
        var varDecls = new List<VarDecl>();
        foreach (var instruction in instructions)
        {
            if (instruction.Opcode == "VAR")
            {
                AnalyzeVarDeclaration(instruction, id, paramBindings, varDecls, declared, functions, diagnostics);
                continue;
            }

            AnalyzeInstruction(instruction, block, blockById, options, signature, paramBindings, declared, diagnostics);
            executable.Add(instruction);
        }

        method.Analysis = new BlockAnalysis
        {
            Block = block,
            Signature = signature,
            Instructions = executable,
            VarDeclarations = varDecls,
            ParamBindings = paramBindings,
        };
    }

    /// <summary>
    /// 类与实例指令的跨块校验：<c>NEW</c> 的类名、<c>CALL @类名.方法名</c> 的目标与实参个数。
    /// <para>
    /// 这些判定需要全文档的类表，因此放在块分析之后统一做；运行块与方法体都在扫描范围内
    /// （方法可以 <c>NEW</c>，也可以调用同类或其它类的方法）。
    /// </para>
    /// </summary>
    public static void LinkClassInstructions(
        IReadOnlyList<BlockAnalysis> analyses,
        IReadOnlyList<PrtaClass> classes,
        List<PrtaDiagnostic> diagnostics)
    {
        var byName = new Dictionary<string, PrtaClass>(StringComparer.Ordinal);
        foreach (var cls in classes)
        {
            byName.TryAdd(cls.Name, cls);
        }

        foreach (var analysis in analyses)
        {
            foreach (var instruction in analysis.Instructions)
            {
                switch (instruction.Opcode)
                {
                    case "NEW":
                        LinkNew(instruction, analysis.Block.Id, byName, diagnostics);
                        break;
                    case "CALL":
                        LinkMemberCall(instruction, analysis.Block.Id, byName, diagnostics);
                        break;
                }
            }
        }
    }

    private static void LinkNew(
        ParsedInstruction instruction,
        string blockId,
        Dictionary<string, PrtaClass> classes,
        List<PrtaDiagnostic> diagnostics)
    {
        if (instruction.Operands.Count < 2
            || instruction.Operands[1].Kind != OperandKind.Immediate
            || instruction.Operands[1].Text.Length < 2
            || instruction.Operands[1].Text[0] != '"')
        {
            return; // 形态问题已在 AnalyzeClassInstruction 报过
        }

        var name = PrtaLiterals.Decode(instruction.Operands[1]).Text ?? string.Empty;
        if (!classes.ContainsKey(name))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, instruction.Line,
                "NEW 的类名未在文档中声明：" + name));
        }
    }

    private static void LinkMemberCall(
        ParsedInstruction instruction,
        string blockId,
        Dictionary<string, PrtaClass> classes,
        List<PrtaDiagnostic> diagnostics)
    {
        if (instruction.Operands.Count == 0 || instruction.Operands[0].Kind != OperandKind.PortRef)
        {
            return;
        }

        var target = instruction.Operands[0].Detail ?? string.Empty;
        var dot = target.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0 || dot >= target.Length - 1)
        {
            return; // 普通跨块调用，已在 AnalyzeCallInstruction 校验
        }

        if (!classes.TryGetValue(target[..dot], out var cls))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, instruction.Line,
                "CALL 的类未在文档中声明：@" + target));
            return;
        }

        if (cls.FindMethod(target[(dot + 1)..]) is not { } method)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, instruction.Line,
                "CALL 的方法未在类中声明：@" + target));
            return;
        }

        // CALL @类.方法, rdst, 接收者, 实参…：目的操作数之后至少要有接收者。
        var argCount = instruction.Operands.Count - 3;
        if (argCount < 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, instruction.Line,
                "CALL @" + target + " 缺少接收者实例。"));
            return;
        }

        if (argCount != method.Parameters.Count)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, instruction.Line,
                "CALL @" + target + " 实参个数 " + argCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " ≠ 形参个数 " + method.Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "。"));
        }
    }
}
