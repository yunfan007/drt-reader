using System.Globalization;
using System.Numerics;
using System.Text;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// <c>filter</c> / <c>map</c> 的表达式字符串求值器（标准附录 B B.3「表达式字符串规则」）。
/// <para>
/// **为什么单独实现而不复用指令层**：表达式字符串是白名单函数的一个参数，不是一段 DJA 程序——
/// 它没有寄存器、没有名变量、没有指令流，只有一个占位符 <c>x</c>。给它的一小套文法（字面量、
/// <c>x</c>、成员访问、算术、关系、逻辑、括号）刚好够表达「筛什么、变成什么」，也刚好不给
/// 任何绕出白名单的口子：这里没有函数调用、没有赋值、没有 <c>{{ }}</c>。
/// </para>
/// <para>
/// 文法（12.3 的运算语义，优先级由低到高）：<c>||</c> → <c>&amp;&amp;</c> → 关系 →
/// 加减 → 乘除取模 → 一元 → 主体。
/// </para>
/// </summary>
internal static class PrtaExpression
{
    /// <summary>在元素 <paramref name="item"/> 作为 <c>x</c> 的语境下求值。</summary>
    internal static PrtaValue Evaluate(string expression, PrtaValue item)
    {
        var tokens = Tokenize(expression);
        var parser = new PrtaExpressionParser(tokens, item);
        var value = parser.ParseLogicalOr();
        parser.ExpectEnd();
        return value;
    }

    private static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && i + 1 < source.Length && char.IsAsciiDigit(source[i + 1])))
            {
                var start = i;
                while (i < source.Length && (char.IsAsciiDigit(source[i]) || source[i] == '.'))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Number, source[start..i]));
                continue;
            }

            if (c is '"' or '\'')
            {
                var quote = c;
                var sb = new StringBuilder();
                i++;
                while (i < source.Length && source[i] != quote)
                {
                    if (source[i] == '\\' && i + 1 < source.Length)
                    {
                        i++;
                        sb.Append(source[i] switch
                        {
                            'n' => '\n',
                            't' => '\t',
                            'r' => '\r',
                            _ => source[i],
                        });
                        i++;
                        continue;
                    }

                    sb.Append(source[i]);
                    i++;
                }

                if (i >= source.Length)
                {
                    throw new PrtaRuntimeException("E_LEX", "表达式字符串里的字符串未闭合：" + source);
                }

                i++;
                tokens.Add(new Token(TokenKind.Text, sb.ToString()));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_'))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Name, source[start..i]));
                continue;
            }

            if (i + 1 < source.Length)
            {
                var pair = source.Substring(i, 2);
                if (pair is "==" or "!=" or "<=" or ">=" or "&&" or "||")
                {
                    tokens.Add(new Token(TokenKind.Symbol, pair));
                    i += 2;
                    continue;
                }
            }

            if ("+-*/%<>!()[],.".Contains(c, StringComparison.Ordinal))
            {
                tokens.Add(new Token(TokenKind.Symbol, c.ToString()));
                i++;
                continue;
            }

            throw new PrtaRuntimeException("E_LEX", "表达式字符串含非法字符「" + c + "」：" + source);
        }

        return tokens;
    }
}
