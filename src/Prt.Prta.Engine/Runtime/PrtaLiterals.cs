using System.Globalization;
using System.Text;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 立即数的解码（6.5 / 12.2 的字面量形态）。
/// <para>
/// 解析器给出的 <c>Detail</c> 已经是归一化后的形态（整数原样、定点数补足两位、字符串为 ECMAScript
/// 双引号字面量），所以这里只做「从字形到值」的最后一步；不在这一步重新做词法判定。
/// </para>
/// <para>
/// 解释器解指令操作数、类声明解字段初值，走的是**同一份**解码，避免两处对同一个字面量给出不同值。
/// </para>
/// </summary>
internal static class PrtaLiterals
{
    public static PrtaValue Decode(Operand operand)
    {
        var text = operand.Text;
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            return PrtaValue.FromString(Unquote(text));
        }

        return operand.Detail switch
        {
            "true" => PrtaValue.FromBoolean(true),
            "false" => PrtaValue.FromBoolean(false),
            "null" => PrtaValue.Null,
            null => throw new PrtaRuntimeException("E_LEX", "无法解码的立即数：" + text),
            var detail when detail.StartsWith("date:", StringComparison.Ordinal) => DecodeDate(detail[5..], text),
            var detail => DecodeNumber(detail),
        };
    }

    /// <summary>日期字面量（12.2.2）：形态已由解析器校验，这里判定日历合法性。</summary>
    private static PrtaValue DecodeDate(string body, string text)
    {
        var formats = new[] { "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" };
        if (DateTime.TryParseExact(body, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var value))
        {
            return PrtaValue.FromDate(value);
        }

        throw new PrtaRuntimeException("E_NUM", "日期字面量不是合法日期：" + text);
    }

    private static PrtaValue DecodeNumber(string detail)
    {
        var dot = detail.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            if (long.TryParse(detail, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer))
            {
                return PrtaValue.FromInteger(integer);
            }

            throw new PrtaRuntimeException("E_LEX", "整数字面量超出 64 位范围：" + detail);
        }

        var negative = detail.StartsWith('-');
        var body = negative ? detail[1..] : detail;
        var point = body.IndexOf('.', StringComparison.Ordinal);
        var integerPart = body[..point];
        var fractionPart = body[(point + 1)..];
        return PrtaValue.FromScaled(PrtaDecimalMath.ParseScaled(integerPart, fractionPart, negative));
    }

    /// <summary>还原字符串字面量：只处理 <c>\" \\ \n \r \t</c> 五种转义（与解析器的归一化集合一致）。</summary>
    private static string Unquote(string literal)
    {
        var body = literal[1..^1];
        var sb = new StringBuilder(body.Length);
        for (var i = 0; i < body.Length; i++)
        {
            var c = body[i];
            if (c != '\\' || i + 1 >= body.Length)
            {
                sb.Append(c);
                continue;
            }

            i++;
            sb.Append(body[i] switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                var escaped => escaped,
            });
        }

        return sb.ToString();
    }
}
