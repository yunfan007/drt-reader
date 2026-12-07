using System.Numerics;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 定点数的整数域运算助手（12.2.1）。
/// <para>
/// 全部规则在这里落地：字面量修约、乘后除 100、除前乘 100，余数一律「就近取偶」。
/// 之所以只用一个 <see cref="RoundDivide"/>，是因为规范对三种场景给的是同一条修约规则；
/// 分散实现迟早会有一处写成「四舍五入」，而那种偏差在 <c>2.675</c> 这类中点上恰好可见。
/// </para>
/// </summary>
public static class PrtaDecimalMath
{
    /// <summary>Decimal 的标度（内部整数 = 值 × 100）。</summary>
    public const int Scale = 100;

    /// <summary>有理数 <paramref name="numerator"/> ÷ <paramref name="denominator"/>，就近取偶到整数。</summary>
    public static BigInteger RoundDivide(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }

        var negative = numerator.Sign < 0 ^ denominator.Sign < 0;
        var dividend = BigInteger.Abs(numerator);
        var divisor = BigInteger.Abs(denominator);
        var quotient = BigInteger.DivRem(dividend, divisor, out var remainder);

        // 就近取偶：余数过半则进位；恰为中点时只向偶数一侧进位。
        var twice = remainder * 2;
        if (twice > divisor || (twice == divisor && !quotient.IsEven))
        {
            quotient += BigInteger.One;
        }

        return negative ? -quotient : quotient;
    }

    /// <summary>
    /// 解析含小数点的字面量为内部整数：小数位超过两位时按就近取偶修约（<c>2.675 → 2.68</c>）。
    /// </summary>
    /// <param name="integerPart">整数部分（不含符号）。</param>
    /// <param name="fractionPart">小数部分（不含小数点）。</param>
    /// <param name="negative">是否为负数。</param>
    public static BigInteger ParseScaled(string integerPart, string fractionPart, bool negative)
    {
        var whole = BigInteger.Parse(integerPart, System.Globalization.CultureInfo.InvariantCulture) * Scale;
        var fraction = ParseFraction(fractionPart);
        var total = whole + fraction;
        return negative ? -total : total;
    }

    /// <summary>把小数部分修约为「×100 后的整数」：只有前两位直接取，其后按就近取偶决定是否进位。</summary>
    private static BigInteger ParseFraction(string fractionPart)
    {
        var head = fractionPart.Length >= 2 ? fractionPart[..2] : fractionPart.PadRight(2, '0');
        var tail = fractionPart.Length > 2 ? fractionPart[2..] : string.Empty;
        var scaled = BigInteger.Parse(head, System.Globalization.CultureInfo.InvariantCulture);

        if (tail.Length == 0)
        {
            return scaled;
        }

        // 把尾部当作「不足一分」的余量：大于半分进位，恰为半分按偶数。
        var tailValue = BigInteger.Parse(tail, System.Globalization.CultureInfo.InvariantCulture);
        var tailScale = BigInteger.Pow(10, tail.Length);
        var twice = tailValue * 2;
        if (twice > tailScale || (twice == tailScale && !scaled.IsEven))
        {
            scaled += BigInteger.One;
        }

        return scaled;
    }
}
