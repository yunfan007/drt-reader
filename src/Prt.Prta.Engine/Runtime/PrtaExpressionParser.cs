using System.Globalization;
using System.Numerics;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 表达式字符串的递归下降解析器（附录 B B.3「表达式字符串规则」）。
/// <para>
/// 与 <see cref="PrtaExpression"/> 分文件：分词留在 <see cref="PrtaExpression"/>，
/// 语法分析与求值在这里；两侧共用 <see cref="Token"/> 与 <see cref="TokenKind"/>。
/// </para>
/// </summary>
internal sealed class PrtaExpressionParser
{
    private readonly List<Token> _tokens;

    private readonly PrtaValue _item;

    internal PrtaExpressionParser(List<Token> tokens, PrtaValue item)
    {
        _tokens = tokens;
        _item = item;
    }

    private int _index;

        private bool AtEnd => _index >= _tokens.Count;

        private Token Current => _tokens[_index];

        internal void ExpectEnd()
        {
            if (!AtEnd)
            {
                throw new PrtaRuntimeException("E_LEX", "表达式字符串有多余内容：" + Current.Text);
            }
        }

        private bool TryTake(string symbol)
        {
            if (!AtEnd && Current.Kind == TokenKind.Symbol && Current.Text == symbol)
            {
                _index++;
                return true;
            }

            return false;
        }

        private void Expect(string symbol)
        {
            if (!TryTake(symbol))
            {
                throw new PrtaRuntimeException("E_LEX", "表达式字符串缺少「" + symbol + "」");
            }
        }

        internal PrtaValue ParseLogicalOr()
        {
            var left = ParseLogicalAnd();
            while (TryTake("||"))
            {
                var right = ParseLogicalAnd();
                left = PrtaValue.FromBoolean(left.IsTruthy() || right.IsTruthy());
            }

            return left;
        }

        private PrtaValue ParseLogicalAnd()
        {
            var left = ParseComparison();
            while (TryTake("&&"))
            {
                var right = ParseComparison();
                left = PrtaValue.FromBoolean(left.IsTruthy() && right.IsTruthy());
            }

            return left;
        }

        private PrtaValue ParseComparison()
        {
            var left = ParseAdditive();
            while (!AtEnd && Current.Kind == TokenKind.Symbol)
            {
                var op = Current.Text;
                if (op is not ("==" or "!=" or "<" or "<=" or ">" or ">="))
                {
                    return left;
                }

                _index++;
                var right = ParseAdditive();
                left = op switch
                {
                    "==" => PrtaValue.FromBoolean(PrtaArithmetic.Equal(left, right)),
                    "!=" => PrtaValue.FromBoolean(!PrtaArithmetic.Equal(left, right)),
                    "<" => PrtaValue.FromBoolean(PrtaArithmetic.Compare(left, right) < 0),
                    "<=" => PrtaValue.FromBoolean(PrtaArithmetic.Compare(left, right) <= 0),
                    ">" => PrtaValue.FromBoolean(PrtaArithmetic.Compare(left, right) > 0),
                    _ => PrtaValue.FromBoolean(PrtaArithmetic.Compare(left, right) >= 0),
                };
            }

            return left;
        }

        private PrtaValue ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (!AtEnd && Current.Kind == TokenKind.Symbol && Current.Text is "+" or "-")
            {
                var op = Current.Text;
                _index++;
                var right = ParseMultiplicative();
                left = op == "+" ? PrtaArithmetic.Add(left, right) : PrtaArithmetic.Subtract(left, right);
            }

            return left;
        }

        private PrtaValue ParseMultiplicative()
        {
            var left = ParseUnary();
            while (!AtEnd && Current.Kind == TokenKind.Symbol && Current.Text is "*" or "/" or "%")
            {
                var op = Current.Text;
                _index++;
                var right = ParseUnary();
                left = op switch
                {
                    "*" => PrtaArithmetic.Multiply(left, right),
                    "/" => PrtaArithmetic.Divide(left, right),
                    _ => PrtaArithmetic.Modulo(left, right),
                };
            }

            return left;
        }

        private PrtaValue ParseUnary()
        {
            if (TryTake("-"))
            {
                return PrtaArithmetic.Negate(ParseUnary());
            }

            if (TryTake("!"))
            {
                return PrtaValue.FromBoolean(!ParseUnary().IsTruthy());
            }

            return ParsePostfix();
        }

        private PrtaValue ParsePostfix()
        {
            var value = ParsePrimary();
            while (true)
            {
                if (TryTake("."))
                {
                    if (AtEnd || Current.Kind != TokenKind.Name)
                    {
                        throw new PrtaRuntimeException("E_LEX", "表达式字符串的成员访问缺少字段名");
                    }

                    var field = Current.Text;
                    _index++;
                    value = Member(value, field);
                    continue;
                }

                if (TryTake("["))
                {
                    var key = ParseLogicalOr();
                    Expect("]");
                    value = Member(value, key.Kind == PrtaValueKind.String ? key.Text ?? string.Empty : key.ToDisplayText());
                    continue;
                }

                return value;
            }
        }

        private PrtaValue ParsePrimary()
        {
            if (TryTake("("))
            {
                var inner = ParseLogicalOr();
                Expect(")");
                return inner;
            }

            if (AtEnd)
            {
                throw new PrtaRuntimeException("E_LEX", "表达式字符串意外结束");
            }

            var token = Current;
            _index++;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    return Number(token.Text);
                case TokenKind.Text:
                    return PrtaValue.FromString(token.Text);
                case TokenKind.Name:
                    return token.Text switch
                    {
                        "x" => _item,
                        "true" => PrtaValue.FromBoolean(true),
                        "false" => PrtaValue.FromBoolean(false),
                        "null" => PrtaValue.Null,
                        _ => throw new PrtaRuntimeException(
                            "E_LEX",
                            "表达式字符串里只能出现占位符 x 与字面量，不能引用「" + token.Text + "」"),
                    };
                default:
                    throw new PrtaRuntimeException("E_LEX", "表达式字符串含无法求值的符号「" + token.Text + "」");
            }
        }

        private static PrtaValue Number(string text)
        {
            if (text.Contains('.', StringComparison.Ordinal))
            {
                var parts = text.Split('.');
                var scaled = PrtaDecimalMath.ParseScaled(parts[0], parts[1], negative: false);
                return PrtaValue.FromScaled(scaled);
            }

            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)
                ? PrtaValue.FromInteger(integer)
                : PrtaValue.FromScaled(BigInteger.Parse(text, CultureInfo.InvariantCulture) * PrtaDecimalMath.Scale);
        }

        private static PrtaValue Member(PrtaValue value, string field)
        {
            if (value.Kind != PrtaValueKind.Map)
            {
                throw new PrtaRuntimeException("E_TYPE", "成员访问需要 Map，实际为「" + value.TypeName() + "」");
            }

            return value.Entries is { } entries && entries.TryGetValue(field, out var found)
                ? found
                : PrtaValue.Null;
        }
}