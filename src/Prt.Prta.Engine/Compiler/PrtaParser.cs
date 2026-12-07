using System.Text;
using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>签名解析结果（失败时抛 <see cref="PrtaCompileException"/>）。</summary>
internal static class PrtaParser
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
        "PUSH", "POP", "EMIT", "LOADVAR", "LOADPORT", "HALT", "NOP",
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

    /// <summary>操作数分类（第 6.5 节）；无法识别返回 null。</summary>
    public static Operand? ClassifyOperand(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        // 关系操作数（== / != / < / <= / > / >=）按立即数口径传递。
        if (ValidRels.Contains(text, StringComparer.Ordinal))
        {
            return new Operand(OperandKind.Immediate, text, text);
        }

        if (text[0] == '@')
        {
            // 5.4：`@` 紧随合法的 `YYYY-MM-DD[THH:MM[:SS]]` 才是日期字面量（12.2.2），
            // 否则按端口引用解析——`@端口` 与 `@2026-09-13` 靠形态区分，不靠位置猜。
            if (TryParseDateLiteral(text, out var normalizedDate))
            {
                return new Operand(OperandKind.Immediate, text, "date:" + normalizedDate);
            }

            var name = text[1..];
            if (IsIdentifier(name))
            {
                return new Operand(OperandKind.PortRef, text, name);
            }

            // 成员调用目标 `@类名.方法名`（16.6.1）：点号分隔两个标识符。
            // 端口 id 不含点号，因此这一形态不会与端口引用混淆。
            var dot = name.IndexOf('.', StringComparison.Ordinal);
            return dot > 0
                   && dot < name.Length - 1
                   && IsIdentifier(name[..dot])
                   && IsIdentifier(name[(dot + 1)..])
                ? new Operand(OperandKind.PortRef, text, name)
                : null;
        }

        if (text[0] == '$')
        {
            var name = text[1..];
            return IsIdentifier(name) ? new Operand(OperandKind.VarRef, text, name) : null;
        }

        if (text[0] == '"' && text.Length >= 2 && text[^1] == '"')
        {
            return new Operand(OperandKind.Immediate, text, NormalizeString(text));
        }

        if (text is "true" or "false" or "null")
        {
            return new Operand(OperandKind.Immediate, text, text);
        }

        if (text[0] is '-' or (>= '0' and <= '9'))
        {
            return ClassifyNumber(text) is { } normalized
                ? new Operand(OperandKind.Immediate, text, normalized)
                : null;
        }

        // 布局常量（13.12.3.1）：`PTSIZE_*` / `PTAGSIZE_*` / `PTAG_*` / `PTR_*` 是内置的不可变整数常量，
        // 按数值内联成立即数（20.6）。它们因此既不能当变量赋值，也不需要 VAR 声明。
        if (PrtaLayout.TryResolve(text, out var constant))
        {
            return new Operand(OperandKind.Immediate, text,
                constant.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // 常量算式（13.12.3.1 示范的 `PTSIZE_INTEGER * 2`）：只由整数与布局常量组成，
        // 且至少含一个布局常量，才按立即数求值——含普通标识符的算式属于运行期运算，不在此处。
        if (TryEvaluateConstantExpression(text, out var computed))
        {
            return new Operand(OperandKind.Immediate, text,
                computed.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (IsRegister(text, out var rIndex))
        {
            return new Operand(OperandKind.Register, text, rIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (IsParamSlot(text, out var pIndex))
        {
            return new Operand(OperandKind.ParamSlot, text, pIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (IsIdentifier(text))
        {
            return new Operand(OperandKind.Named, text, text);
        }

        return null;
    }

    /// <summary>
    /// 日期字面量（12.2.2）：<c>@</c> 之后必须是固定位数的 <c>YYYY-MM-DD[THH:MM[:SS]]</c>。
    /// 形态匹配才按日期处理，日历合法性留到求值阶段（<c>@2023-02-29</c> 是求值错误，不是词法回退）。
    /// </summary>
    public static bool TryParseDateLiteral(string text, out string normalized)
    {
        normalized = string.Empty;
        if (text.Length < 11 || text[0] != '@')
        {
            return false;
        }

        var body = text[1..];
        if (body.Length < 10
            || !IsDigits(body, 0, 4)
            || body[4] != '-'
            || !IsDigits(body, 5, 2)
            || body[7] != '-'
            || !IsDigits(body, 8, 2))
        {
            return false;
        }

        if (body.Length > 10)
        {
            var timePart = body[10..];
            if (!IsClockText(timePart))
            {
                return false;
            }
        }

        normalized = body;
        return true;
    }

    private static bool IsClockText(string text)
    {
        if (text.Length is not (6 or 9) || text[0] != 'T' || text[3] != ':')
        {
            return false;
        }

        if (!IsDigits(text, 1, 2) || !IsDigits(text, 4, 2))
        {
            return false;
        }

        return text.Length == 6 || (text[6] == ':' && IsDigits(text, 7, 2));
    }

    /// <summary><paramref name="text"/> 自 <paramref name="start"/> 起的 <paramref name="count"/> 个字符是否全为 ASCII 数字。</summary>
    private static bool IsDigits(string text, int start, int count)
    {
        if (start + count > text.Length)
        {
            return false;
        }

        for (var i = start; i < start + count; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 常量算式求值（13.12.3.1）：只接受整数、布局常量与 <c>+ - * /</c>，且必须含至少一个布局常量。
    /// 按 <c>*</c> / <c>/</c> 优先、同级从左到右求值；除法必须整除，否则整条算式不成立。
    /// </summary>
    public static bool TryEvaluateConstantExpression(string text, out long value)
    {
        value = 0;
        if (!text.Any(c => c is '*' or '/' or '+' or '-') || text.Length == 0)
        {
            return false;
        }

        var terms = new List<long>();
        var ops = new List<char>();
        var sawConstant = false;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == ' ')
            {
                i++;
                continue;
            }

            if (c is '*' or '/' or '+' or '-')
            {
                // 词条位置出现运算符：只允许算式首位的负号（形如 `-PTSIZE_TAG`）。
                if (terms.Count == ops.Count + 1)
                {
                    ops.Add(c);
                    i++;
                    continue;
                }

                if (c == '-' && terms.Count == ops.Count)
                {
                    i++;
                    while (i < text.Length && text[i] == ' ')
                    {
                        i++;
                    }

                    if (!ReadTerm(text, ref i, out var negated, out var negatedIsConstant))
                    {
                        return false;
                    }

                    sawConstant |= negatedIsConstant;
                    terms.Add(-negated);
                    continue;
                }

                return false;
            }

            if (!ReadTerm(text, ref i, out var term, out var isConstant))
            {
                return false;
            }

            sawConstant |= isConstant;
            terms.Add(term);
        }

        if (!sawConstant || terms.Count != ops.Count + 1)
        {
            return false;
        }

        return FoldConstant(terms, ops, out value);
    }

    private static bool ReadTerm(string text, ref int index, out long term, out bool isConstant)
    {
        term = 0;
        isConstant = false;
        var start = index;
        while (index < text.Length
               && (char.IsAsciiDigit(text[index]) || char.IsAsciiLetter(text[index]) || text[index] == '_'))
        {
            index++;
        }

        if (index == start)
        {
            return false;
        }

        var token = text[start..index];
        if (token.All(char.IsAsciiDigit))
        {
            return long.TryParse(token, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out term);
        }

        isConstant = PrtaLayout.TryResolve(token, out term);
        return isConstant;
    }

    private static bool FoldConstant(List<long> terms, List<char> ops, out long value)
    {
        var values = new List<long>(terms);
        var pendingOps = new List<char>(ops);

        // 先乘除，后加减：这是 12.3 的运算符优先级，常量算式沿用同一口径。
        for (var i = 0; i < pendingOps.Count;)
        {
            if (pendingOps[i] is not ('*' or '/'))
            {
                i++;
                continue;
            }

            var left = values[i];
            var right = values[i + 1];
            if (pendingOps[i] == '/' && (right == 0 || left % right != 0))
            {
                value = 0;
                return false;
            }

            values[i] = pendingOps[i] == '*' ? left * right : left / right;
            values.RemoveAt(i + 1);
            pendingOps.RemoveAt(i);
        }

        value = values[0];
        for (var i = 0; i < pendingOps.Count; i++)
        {
            value = pendingOps[i] == '+' ? value + values[i + 1] : value - values[i + 1];
        }

        return true;
    }

    /// <summary>
    /// 数值立即数：整数原样；定点数归一化成两位小数字符串；非法返回 null。
    /// <para>
    /// 小数位超过两位时按 12.2.1「就近取偶」修约（<c>2.675</c> → <c>2.68</c>、
    /// <c>2.665</c> → <c>2.66</c>），而不是判成词法错误——标准明确要求接受并修约。
    /// </para>
    /// </summary>
    public static string? ClassifyNumber(string text)
    {
        var t = text;
        var negative = t.StartsWith('-');
        if (negative)
        {
            t = t[1..];
        }

        if (t.Length == 0)
        {
            return null;
        }

        var dot = t.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return t.All(char.IsAsciiDigit) ? text : null;
        }

        var intPart = t[..dot];
        var fracPart = t[(dot + 1)..];
        if (intPart.Length == 0 || !intPart.All(char.IsAsciiDigit))
        {
            return null;
        }

        if (fracPart.Length == 0 || !fracPart.All(char.IsAsciiDigit))
        {
            return null;
        }

        if (fracPart.Length > 2)
        {
            var kept = System.Numerics.BigInteger.Parse(
                intPart + fracPart[..2],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture);
            var rest = fracPart[2..];
            var roundUp = rest[0] > '5'
                || (rest[0] == '5' && rest.AsSpan(1).ContainsAnyExcept('0'));
            if (rest[0] == '5' && !rest.AsSpan(1).ContainsAnyExcept('0'))
            {
                // 恰在中点：取偶。
                roundUp = !kept.IsEven;
            }

            if (roundUp)
            {
                kept += System.Numerics.BigInteger.One;
            }

            var digits = kept.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (digits.Length < 3)
            {
                digits = digits.PadLeft(3, '0');
            }

            return (negative ? "-" : string.Empty) + digits[..^2] + "." + digits[^2..];
        }

        fracPart = fracPart.PadRight(2, '0');
        return (negative ? "-" : string.Empty) + intPart + "." + fracPart;
    }

    public static bool IsRegister(string text, out int index)
    {
        index = -1;
        if (text.Length < 2 || text[0] != 'r' || !text[1..].All(char.IsAsciiDigit))
        {
            return false;
        }

        // D-18：位数溢出（如 `r99999999999999`）会让 int.Parse 抛异常，而这里其实只需要
        // 回答"是不是 r0..r15"，**不是**就是答案本身，没有任何理由升级成异常。
        if (!int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.None,
                          System.Globalization.CultureInfo.InvariantCulture, out index))
        {
            index = -1;
            return false;
        }
        return index is >= 0 and <= 15;
    }

    public static bool IsParamSlot(string text, out int index)
    {
        index = -1;
        if (text.Length < 2 || text[0] != 'p' || !text[1..].All(char.IsAsciiDigit))
        {
            return false;
        }

        // 同上：不可解析即"不是参数槽写法"，不需要异常。
        if (!int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.None,
                          System.Globalization.CultureInfo.InvariantCulture, out index))
        {
            index = -1;
            return false;
        }
        return index is >= 0 and <= 7;
    }

    /// <summary>标识符：字母或下划线开头，可含字母、数字、下划线（第 6.3 节；CJK 视为字母）。</summary>
    public static bool IsIdentifier(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        if (!char.IsLetter(text[0]) && text[0] != '_')
        {
            return false;
        }

        for (var i = 1; i < text.Length; i++)
        {
            if (!char.IsLetterOrDigit(text[i]) && text[i] != '_')
            {
                return false;
            }
        }

        return true;
    }

    // ─────────────────────────────── 内部 ───────────────────────────────

    private static ParsedInstruction ParseVar(string rest, int line, string blockId, List<PrtaDiagnostic> diagnostics)
    {
        // VAR name[: Type][= imm]
        string name;
        string? type = null;
        Operand? init = null;

        var eq = IndexOfTopLevel(rest, '=');
        var valuePart = string.Empty;
        var declPart = rest;
        if (eq >= 0)
        {
            declPart = rest[..eq].TrimEnd();
            valuePart = rest[(eq + 1)..].Trim();
        }

        var colon = declPart.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            name = declPart[..colon].Trim();
            type = declPart[(colon + 1)..].Trim();
            if (!ValidTypes.Contains(type, StringComparer.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, line, "VAR 类型名非法（8 种类型之一，大小写敏感）：" + type));
                type = null;
            }
        }
        else
        {
            name = declPart.Trim();
        }

        if (!IsIdentifier(name))
        {
            diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, line, "VAR 名变量名不合法：" + name));
            name = string.Empty;
        }

        if (valuePart.Length > 0)
        {
            if (ClassifyOperand(valuePart) is { } operand && operand.Kind == OperandKind.Immediate)
            {
                init = operand;
            }
            else
            {
                diagnostics.Add(new PrtaDiagnostic("E_LEX", blockId, line, "VAR 初始化器只能是立即数：" + valuePart));
            }
        }

        return new ParsedInstruction("VAR", line, Array.Empty<Operand>(), name, type, init);
    }

    private static int IndexOfWhitespace(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOfTopLevel(string text, char target)
    {
        var inString = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && (i == 0 || text[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (c == target && !inString)
            {
                return i;
            }
        }

        return -1;
    }

    private static string NormalizeString(string literal)
    {
        // 去除首尾引号后做 ECMAScript 双引号字面量转义。
        var inner = literal[1..^1];
        var sb = new System.Text.StringBuilder(inner.Length + 2);
        sb.Append('"');
        foreach (var c in inner)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }
}
