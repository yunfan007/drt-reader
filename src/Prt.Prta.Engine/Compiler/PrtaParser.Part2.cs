using System.Text;
using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>签名解析结果（失败时抛 <see cref="PrtaCompileException"/>）。</summary>
internal static partial class PrtaParser
{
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

}
