using System.Text;
using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>签名解析结果（失败时抛 <see cref="PrtaCompileException"/>）。</summary>
internal static partial class PrtaParser
{
    public static readonly string[] ValidTypes =
        { "Null", "Boolean", "Integer", "Decimal", "String", "List", "Map", "Date" };

    public static readonly string[] ValidRels = { "==", "!=", "<", "<=", ">", ">=" };

    public static readonly string[] Opcodes =
    {
        "LOAD", "MOV", "ADD", "SUB", "MUL", "DIV", "MOD", "NEG", "AND", "OR", "NOT", "VAR",
        "IF", "ELSE", "ENDIF", "WHILE", "ENDWHILE", "BREAK", "CONTINUE",
        "CALL", "RETURN",
        "LIST_NEW", "LIST_LEN", "LIST_GET", "LIST_PUSH",
        "MAP_NEW", "MAP_GET", "MAP_SET", "MAP_KEYS", "MAP_VALUES",
        "PUSH", "POP", "EMIT", "LOADVAR", "LOADPORT", "LOADMETA", "HALT", "NOP",
        // 伪内存与指针（13.12、20.7.1）
        "MEM_ALLOC", "MEM_FREE", "MEM_LEN", "MEM_COPY", "MEM_LOAD_B", "MEM_STORE_B",
        "MEM_LOAD", "MEM_STORE",
        "MEM_LOAD_I8", "MEM_LOAD_I16", "MEM_LOAD_I32", "MEM_LOAD_I64",
        "MEM_LOAD_U8", "MEM_LOAD_U16", "MEM_LOAD_U32",
        "MEM_STORE_I8", "MEM_STORE_I16", "MEM_STORE_I32", "MEM_STORE_I64",
        "PTR_ADD", "PTR_SUB", "PTR_DIFF", "PTR_CMP", "PTR_TO_INT",
        // 内存池（13.12.6、20.7.2）
        "POOL_NEW", "POOL_ALLOC", "POOL_FREE", "POOL_RESET", "POOL_LEN",
        // 类与实例（13.13、20.7.3）
        "NEW", "GET", "SET",
    };

    private static readonly HashSet<string> OpcodeSet = new(Opcodes, StringComparer.Ordinal);

    public static bool IsOpcode(string token) => OpcodeSet.Contains(token);

    /// <summary>v5.0 起废止的指令：保留识别以便给出迁移指引。</summary>
    public const string RetiredSyscall = "SYSCALL";

    /// <summary>不安全白名单函数名（仅 <c>unsafe=true</c> 块可用）。</summary>
    public static readonly string[] UnsafeFunctionNames =
    {
        "fileRead", "fileWrite", "fileAppend", "fileExists", "fileList", "fileDelete",
        "httpGet", "httpPost", "clockNow", "randomInteger", "envGet",
    };

    /// <summary>
    /// 默认白名单函数名清单（DRT 标准附录 B 的完整清单，57 个）。
    /// <see cref="PrtaCompileOptions.Whitelist"/> 给出时以之为准。
    /// <para>
    /// **17.4 不可扩展**：清单之外的任何函数都不存在，实现不得以「方便」为名加回
    /// <c>fileRead</c> / <c>httpGet</c> / <c>clockNow</c> / <c>randomInteger</c> / <c>envGet</c>
    /// 一类的宿主能力——它们既不产生确定性结果（17.3），也不在附录 B 的范围内。
    /// </para>
    /// </summary>
    public static readonly string[] DefaultWhitelist =
    {
        // B.1 数值
        "abs", "round", "floor", "ceil", "min", "max", "clamp", "sum", "avg", "mod",
        // B.2 字符串
        "length", "upper", "lower", "strip", "trim", "substring", "startsWith", "endsWith",
        "contains", "split", "join", "replace", "indexOf", "lastIndexOf", "padStart", "padEnd",
        "repeat", "format",
        // B.3 列表 / 映射
        "range", "keys", "values", "size", "first", "last", "get", "concat", "reverse", "unique",
        "sort", "filter", "map", "push", "insert", "setAt", "removeAt", "mapSet", "mapRemove",
        // B.4 类型与通用
        "type", "str", "bool", "isNull", "default",
        // B.5 日期时间
        "date", "dateFormat", "dateAdd", "dateDiff", "datePart", "dateIsLeap",
    };

    /// <summary>函数名 → 大写操作码（逐字符大写；与既有指令名冲突时加 <c>FN_</c> 前缀）。</summary>
    public static string FunctionOpcode(string functionName)
    {
        var upper = functionName.ToUpperInvariant();
        return OpcodeSet.Contains(upper) ? "FN_" + upper : upper;
    }

    /// <summary>构建「操作码 → 函数原名」映射表。</summary>
    public static IReadOnlyDictionary<string, string> BuildFunctionMap(IReadOnlySet<string>? whitelist)
    {
        var names = whitelist is null ? DefaultWhitelist : whitelist.ToArray();
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            map[FunctionOpcode(name)] = name;
        }

        return map;
    }

    /// <summary>不安全白名单函数判定。</summary>
    public static bool IsUnsafeFunction(string functionName)
        => UnsafeFunctionNames.Contains(functionName, StringComparer.Ordinal);

    // ─────────────────────────────── 签名（第 11.2 节） ───────────────────────────────

    /// <summary>解析签名文本；返回 null 表示 sig 属性整体省略。</summary>
    public static PrtaSignature? ParseSignature(string? sigText, List<PrtaDiagnostic> diagnostics, string blockId)
    {
        if (sigText is null)
        {
            return null;
        }

        var text = sigText.Trim();
        if (text.Length == 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "sig 属性为空；要么整体省略，要么给出合法签名。"));
            return null;
        }

        // [identifier] "(" [paramList] ")" ["->" typeRef]
        string? identifier = null;
        var open = text.IndexOf('(', StringComparison.Ordinal);
        if (open < 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "签名缺少 \"(\"：" + sigText));
            return null;
        }

        var head = text[..open].Trim();
        if (head.Length > 0)
        {
            if (!IsIdentifier(head))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "签名标识不是合法标识符：" + head));
                return null;
            }

            identifier = head;
        }

        var close = text.IndexOf(')', open + 1);
        if (close < 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "签名缺少 \")\"：" + sigText));
            return null;
        }

        var tail = text[(close + 1)..].Trim();
        string? returnType = null;
        if (tail.Length > 0)
        {
            if (!tail.StartsWith("->", StringComparison.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "签名 \")\" 之后只允许 \"-> 类型\"：" + tail));
                return null;
            }

            returnType = tail[2..].Trim();
            if (!ValidTypes.Contains(returnType, StringComparer.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "返回类型非法（须为 8 种类型名之一，大小写敏感）：" + returnType));
                return null;
            }
        }

        var paramText = text[(open + 1)..close].Trim();
        var parameters = new List<PrtaParam>();
        if (paramText.Length > 0)
        {
            foreach (var raw in paramText.Split(','))
            {
                var part = raw.Trim();
                var colon = part.IndexOf(':', StringComparison.Ordinal);
                string paramName;
                string? paramType = null;
                if (colon >= 0)
                {
                    paramName = part[..colon].Trim();
                    paramType = part[(colon + 1)..].Trim();
                    if (!ValidTypes.Contains(paramType, StringComparer.Ordinal))
                    {
                        diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "形参类型非法：" + paramType));
                        continue;
                    }
                }
                else
                {
                    paramName = part;
                }

                if (!IsIdentifier(paramName))
                {
                    diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "形参名不是合法标识符：" + part));
                    continue;
                }

                if (paramName.StartsWith('r') && paramName.Length > 1 && paramName[1..].All(char.IsAsciiDigit) && paramName != "r")
                {
                    diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "形参名不得与寄存器名同名：" + paramName));
                    continue;
                }

                if (paramName.StartsWith('p') && paramName.Length > 1 && paramName[1..].All(char.IsAsciiDigit) && paramName != "p")
                {
                    diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "形参名不得与形参槽名同名：" + paramName));
                    continue;
                }

                parameters.Add(new PrtaParam(paramName, paramType));
            }

            if (parameters.Count > 8)
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", blockId, 0, "形参个数超过上限 8。"));
            }
        }

        return new PrtaSignature(identifier, parameters, returnType);
    }

    // ─────────────────────────────── 块体词法 ───────────────────────────────

    /// <summary>把块体文本解析为指令序列（含 VAR 声明）。词法错误写入 diagnostics。</summary>
    public static List<ParsedInstruction> ParseBody(
        string body,
        string blockId,
        IReadOnlyDictionary<string, string> functions,
        List<PrtaDiagnostic> diagnostics)
    {
        var result = new List<ParsedInstruction>();
        var stripped = StripBlockComments(body, blockId, diagnostics);
        var lines = stripped.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = StripComment(lines[i]).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var lineNumber = i + 1;
            var space = IndexOfWhitespace(line);
            var opcode = space < 0 ? line : line[..space];
            var rest = space < 0 ? string.Empty : line[space..].Trim();

            // v5.0：白名单函数以「函数名大写即操作码」的指令形式调用（12.2）。
            var isFunction = false;
            string? functionName = null;
            if (OpcodeSet.Contains(opcode))
            {
                // 普通指令：优先于白名单操作码（既有指令名优先，12.2）。
            }
            else if (functions.TryGetValue(opcode, out var resolved))
            {
                isFunction = true;
                functionName = resolved;
            }
            else
            {
                var asFunctionOpcode = FunctionOpcode(opcode);
                diagnostics.Add(opcode == RetiredSyscall
                    ? new PrtaDiagnostic("E_LEX", blockId, lineNumber,
                        "SYSCALL 已在 PRTA v5.0 废止：白名单函数改为「函数名大写即操作码」，请改写为 FUNC 目的, 实参… 形式（例如 SYSCALL upper, r0, s → UPPER r0, s）。")
                    : functions.ContainsKey(asFunctionOpcode)
                        ? new PrtaDiagnostic("E_LEX", blockId, lineNumber,
                            "白名单函数名须大写后作操作码（v5.0）：" + opcode + " → " + asFunctionOpcode)
                        : new PrtaDiagnostic("E_LEX", blockId, lineNumber, "未知操作码：" + opcode));
                continue;
            }

            if (isFunction)
            {
                var operandsForFunction = SplitOperands(rest);
                var parsedFunction = new List<Operand>(operandsForFunction.Count);
                foreach (var raw in operandsForFunction)
                {
                    if (ClassifyOperand(raw) is { } operand)
                    {
                        parsedFunction.Add(operand);
                    }
                    else
                    {
                        diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, lineNumber, "无法识别的操作数：" + raw));
                    }
                }

                result.Add(new ParsedInstruction(opcode, lineNumber, parsedFunction, null, null, null, functionName));
                continue;
            }

            if (opcode == "VAR")
            {
                result.Add(ParseVar(rest, lineNumber, blockId, diagnostics));
                continue;
            }

            var operands = SplitOperands(rest);
            var parsed = new List<Operand>(operands.Count);
            foreach (var raw in operands)
            {
                if (ClassifyOperand(raw) is { } operand)
                {
                    parsed.Add(operand);
                }
                else
                {
                    diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, lineNumber, "无法识别的操作数：" + raw));
                }
            }

            result.Add(new ParsedInstruction(opcode, lineNumber, parsed, null, null, null));
        }

        return result;
    }

    /// <summary>
    /// 去除块注释（标准 5.7）：<c>&lt;--</c> 与 <c>--&gt;</c> 成对、可跨行、不嵌套，
    /// <c>--&gt;</c> 之后的文本按正常源文本继续解析。注释字符替换为空格（换行保留），
    /// 使行号与列位置不因注释而漂移。未闭合时记 <c>E_LEX</c> 并把余下文本全部视为注释。
    /// </summary>
    public static string StripBlockComments(
        string body,
        string blockId,
        List<PrtaDiagnostic>? diagnostics = null)
    {
        if (body.IndexOf("<--", StringComparison.Ordinal) < 0)
        {
            return body;
        }

        var sb = new StringBuilder(body.Length);
        var i = 0;
        var line = 1;
        var inString = false;

        while (i < body.Length)
        {
            var c = body[i];

            if (!inString && c == '<' && i + 2 < body.Length && body[i + 1] == '-' && body[i + 2] == '-')
            {
                var close = body.IndexOf("-->", i + 3, StringComparison.Ordinal);
                var end = close < 0 ? body.Length : close + 3;
                if (close < 0)
                {
                    diagnostics?.Add(new PrtaDiagnostic(
                        "E_LEX",
                        blockId,
                        line,
                        "块注释未闭合：`<--` 缺少配对的 `-->`（5.7）"));
                }

                for (var k = i; k < end; k++)
                {
                    if (body[k] == '\n')
                    {
                        sb.Append('\n');
                        line++;
                    }
                    else
                    {
                        sb.Append(' ');
                    }
                }

                // 注释两侧的词不能被拼成一个词：补一个空格。
                sb.Append(' ');
                i = end;
                inString = false;
                continue;
            }

            if (c == '"' && (i == 0 || body[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (c == '\n')
            {
                inString = false;
                line++;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    /// <summary>
    /// 去除行注释：`;` 或 `#` 起始至行尾（字符串字面量内均不视为注释，标准 5.7）。
    /// </summary>
    public static string StripComment(string line)
    {
        var inString = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"' && (i == 0 || line[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if ((c == ';' || c == '#') && !inString)
            {
                return line[..i];
            }
        }

        return line;
    }

    /// <summary>按顶层逗号拆分操作数（字符串内的逗号不拆分）。</summary>
    public static List<string> SplitOperands(string text)
    {
        var parts = new List<string>();
        if (text.Length == 0)
        {
            return parts;
        }

        var inString = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && (i == 0 || text[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (c == ',' && !inString)
            {
                parts.Add(text[start..i].Trim());
                start = i + 1;
            }
        }

        parts.Add(text[start..].Trim());
        return parts;
    }
}
