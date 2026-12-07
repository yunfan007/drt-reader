using System.Numerics;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// PRTA 的运算语义（12.2 / 12.2.1 / 12.3）：算术、比较、相等与真值。
/// <para>
/// 三条容易写错、这里刻意钉死的口径：
/// </para>
/// <list type="bullet">
/// <item>整数与 Decimal 混算先提升为 Decimal，结果为 Decimal（12.2.1）；</item>
/// <item>整数溢出按 64 位环绕（12.2），不得抛异常——环绕是本语言规定的可观察结果；</item>
/// <item>布尔与 null 参与算术是 <c>E_TYPE</c>，不是「当作 0 / 1 用」。</item>
/// </list>
/// </summary>
public static class PrtaArithmetic
{
    /// <summary>加法。</summary>
    public static PrtaValue Add(PrtaValue left, PrtaValue right)
    {
        if (left.Kind == PrtaValueKind.Integer && right.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(unchecked(left.Integer + right.Integer));
        }

        if (!TryPromote(left, right, out var a, out var b))
        {
            throw TypeError(left, right, "相加");
        }

        return PrtaValue.FromScaled(a + b);
    }

    /// <summary>减法。</summary>
    public static PrtaValue Subtract(PrtaValue left, PrtaValue right)
    {
        if (left.Kind == PrtaValueKind.Integer && right.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(unchecked(left.Integer - right.Integer));
        }

        if (!TryPromote(left, right, out var a, out var b))
        {
            throw TypeError(left, right, "相减");
        }

        return PrtaValue.FromScaled(a - b);
    }

    /// <summary>乘法：Decimal 参与时按「两内部整数相乘后除 100、余数就近取偶」。</summary>
    public static PrtaValue Multiply(PrtaValue left, PrtaValue right)
    {
        if (left.Kind == PrtaValueKind.Integer && right.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(unchecked(left.Integer * right.Integer));
        }

        if (!TryPromote(left, right, out var a, out var b))
        {
            throw TypeError(left, right, "相乘");
        }

        return PrtaValue.FromScaled(PrtaDecimalMath.RoundDivide(a * b, PrtaDecimalMath.Scale));
    }

    /// <summary>除法：Decimal 参与时按「被除数 × 100 后除以除数，商就近取偶」；除数为零为 <c>E_NUM</c>。</summary>
    public static PrtaValue Divide(PrtaValue left, PrtaValue right)
    {
        if (IsZero(right))
        {
            throw new PrtaRuntimeException("E_NUM", "除数为零");
        }

        if (left.Kind == PrtaValueKind.Integer && right.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(IntDivide(left.Integer, right.Integer));
        }

        if (!TryPromote(left, right, out var a, out var b))
        {
            throw TypeError(left, right, "相除");
        }

        return PrtaValue.FromScaled(PrtaDecimalMath.RoundDivide(a * PrtaDecimalMath.Scale, b));
    }

    /// <summary>取余：符号随被除数；除数为零为 <c>E_NUM</c>。</summary>
    public static PrtaValue Modulo(PrtaValue left, PrtaValue right)
    {
        if (IsZero(right))
        {
            throw new PrtaRuntimeException("E_NUM", "除数为零");
        }

        if (left.Kind == PrtaValueKind.Integer && right.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(IntRemainder(left.Integer, right.Integer));
        }

        if (!TryPromote(left, right, out var a, out var b))
        {
            throw TypeError(left, right, "取余");
        }

        var quotient = PrtaDecimalMath.RoundDivide(a, b);
        return PrtaValue.FromScaled(a - (quotient * b));
    }

    /// <summary>取负。</summary>
    public static PrtaValue Negate(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.Integer => PrtaValue.FromInteger(unchecked(-value.Integer)),
        PrtaValueKind.Decimal => PrtaValue.FromScaled(-value.Scaled),
        _ => throw new PrtaRuntimeException("E_TYPE", "「" + value.TypeName() + "」不能取负"),
    };

    /// <summary>
    /// 关系比较（<c>== != &lt; &lt;= &gt; &gt;=</c>）。返回负数 / 零 / 正数。
    /// 相等的跨类型判断走 <see cref="Equal"/>；顺序比较要求两侧同族。
    /// </summary>
    public static int Compare(PrtaValue left, PrtaValue right)
    {
        if (TryPromote(left, right, out var a, out var b))
        {
            return a.CompareTo(b);
        }

        if (left.Kind == PrtaValueKind.String && right.Kind == PrtaValueKind.String)
        {
            return string.CompareOrdinal(left.Text, right.Text);
        }

        if (left.Kind == PrtaValueKind.Boolean && right.Kind == PrtaValueKind.Boolean)
        {
            return left.Boolean.CompareTo(right.Boolean);
        }

        if (left.Kind == PrtaValueKind.Date && right.Kind == PrtaValueKind.Date)
        {
            return left.Date.CompareTo(right.Date);
        }

        if (left.Kind == PrtaValueKind.Null && right.Kind == PrtaValueKind.Null)
        {
            return 0;
        }

        throw TypeError(left, right, "比较");
    }

    /// <summary>相等判断：数值跨 Integer/Decimal 提升后比较，容器按结构逐项比较。</summary>
    public static bool Equal(PrtaValue left, PrtaValue right)
    {
        if (TryPromote(left, right, out var a, out var b))
        {
            return a == b;
        }

        if (left.Kind != right.Kind)
        {
            return false;
        }

        return left.Kind switch
        {
            PrtaValueKind.Null => true,
            PrtaValueKind.Boolean => left.Boolean == right.Boolean,
            PrtaValueKind.String => string.Equals(left.Text, right.Text, StringComparison.Ordinal),
            PrtaValueKind.Date => left.Date == right.Date,
            PrtaValueKind.List => ListsEqual(left, right),
            PrtaValueKind.Map => MapsEqual(left, right),
            _ => false,
        };
    }

    private static bool ListsEqual(PrtaValue left, PrtaValue right)
    {
        if (left.Items is not { } a || right.Items is not { } b || a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!Equal(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MapsEqual(PrtaValue left, PrtaValue right)
    {
        if (left.Entries is not { } a || right.Entries is not { } b || a.Count != b.Count)
        {
            return false;
        }

        foreach (var pair in a)
        {
            if (!b.TryGetValue(pair.Key, out var other) || !Equal(pair.Value, other))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>两侧都是数值时提升为「内部整数 ×100」；否则返回 false。</summary>
    private static bool TryPromote(PrtaValue left, PrtaValue right, out BigInteger a, out BigInteger b)
    {
        a = BigInteger.Zero;
        b = BigInteger.Zero;
        if (!IsNumeric(left) || !IsNumeric(right))
        {
            return false;
        }

        a = ToScaled(left);
        b = ToScaled(right);
        return true;
    }

    private static bool IsNumeric(PrtaValue value) =>
        value.Kind is PrtaValueKind.Integer or PrtaValueKind.Decimal;

    private static BigInteger ToScaled(PrtaValue value) => value.Kind == PrtaValueKind.Integer
        ? new BigInteger(value.Integer) * PrtaDecimalMath.Scale
        : value.Scaled;

    private static bool IsZero(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.Integer => value.Integer == 0,
        PrtaValueKind.Decimal => value.Scaled.IsZero,
        _ => false,
    };

    /// <summary>整数除法：向零截断；<c>long.MinValue / -1</c> 按 64 位环绕得到自身。</summary>
    private static long IntDivide(long left, long right)
    {
        if (left == long.MinValue && right == -1)
        {
            return long.MinValue;
        }

        return left / right;
    }

    private static long IntRemainder(long left, long right)
    {
        if (left == long.MinValue && right == -1)
        {
            return 0;
        }

        return left % right;
    }

    private static PrtaRuntimeException TypeError(PrtaValue left, PrtaValue right, string action) =>
        new("E_TYPE", "「" + left.TypeName() + "」与「" + right.TypeName() + "」不能" + action);
}
