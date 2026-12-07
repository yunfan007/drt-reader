using System.Globalization;
using System.Numerics;
using System.Text;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一个 PRTA 值（12.2 的封闭类型集合）。
/// <para>
/// **Decimal 的内部表示**：<see cref="Scaled"/> 是「值 × 100」的任意精度整数，
/// 与 12.2.1 的字形表示逐字对应。用 <see cref="BigInteger"/> 而不是 <c>long</c>
/// 的理由也是 12.2.1 的规范要求：中间结果必须按内在无限精度求值，
/// 不得因 64 位乘积（如 314 × 314）溢出、截断或退化为浮点。
/// </para>
/// <para>
/// **可观察语义**：列表与映射按引用共享（<c>LOAD r1, r0</c> 之后两者指向同一容器），
/// 这与 14.7 的「<c>LIST_PUSH</c> 原地修改 <c>rd</c>」一致——若按值复制，
/// 同一段程序在转译执行与解释执行下会得出不同结果。
/// </para>
/// </summary>
public sealed class PrtaValue
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private PrtaValue(PrtaValueKind kind) => Kind = kind;

    /// <summary>值的类型。</summary>
    public PrtaValueKind Kind { get; }

    /// <summary>Integer 的值（<see cref="PrtaValueKind.Integer"/> 时有效）。</summary>
    public long Integer { get; private init; }

    /// <summary>Decimal 的内部整数（值 × 100，<see cref="PrtaValueKind.Decimal"/> 时有效）。</summary>
    public BigInteger Scaled { get; private init; }

    /// <summary>Boolean 的值。</summary>
    public bool Boolean { get; private init; }

    /// <summary>String 的值（Null 时为 <c>null</c>）。</summary>
    public string? Text { get; private init; }

    /// <summary>List 的元素（原地可改，见类型注释）。</summary>
    public List<PrtaValue>? Items { get; private init; }

    /// <summary>Map 的键值对（按码点升序）。</summary>
    public SortedDictionary<string, PrtaValue>? Entries { get; private init; }

    /// <summary>Date 的日历字段（无时区）。</summary>
    public DateTime Date { get; private init; }

    /// <summary>Pointer 的 32 位无符号地址（13.12.1）；<c>null</c> 约定为 0。</summary>
    public uint Address { get; private init; }

    /// <summary>Pointer 所属的地址空间：帧地址或池地址，两者语义不同、不得跨用（13.12.6）。</summary>
    internal PrtaAddressSpace AddressSpace { get; private init; }

    /// <summary>池地址所属池的帧地址（仅 <see cref="PrtaAddressSpace.Pool"/> 时有效）。</summary>
    public uint PoolAddress { get; private init; }

    /// <summary>Object 的实例（13.13）；按引用共享。</summary>
    internal PrtaInstance? Instance { get; private init; }

    /// <summary>空值单例。</summary>
    public static PrtaValue Null { get; } = new(PrtaValueKind.Null);

    /// <summary>整数。</summary>
    public static PrtaValue FromInteger(long value) => new(PrtaValueKind.Integer) { Integer = value };

    /// <summary>定点数（内部整数 = 值 × 100）。</summary>
    public static PrtaValue FromScaled(BigInteger scaled) => new(PrtaValueKind.Decimal) { Scaled = scaled };

    /// <summary>布尔。</summary>
    public static PrtaValue FromBoolean(bool value) => new(PrtaValueKind.Boolean) { Boolean = value };

    /// <summary>字符串。</summary>
    public static PrtaValue FromString(string value) => new(PrtaValueKind.String) { Text = value };

    /// <summary>日期时间。</summary>
    public static PrtaValue FromDate(DateTime value) => new(PrtaValueKind.Date) { Date = value };

    /// <summary>帧地址空间的指针（<c>MEM_ALLOC</c> / <c>POOL_NEW</c> 的返回值）。</summary>
    public static PrtaValue FromPointer(uint address) =>
        new(PrtaValueKind.Pointer) { Address = address, AddressSpace = PrtaAddressSpace.Frame };

    /// <summary>类实例的引用（<c>NEW</c> 的返回值）。</summary>
    internal static PrtaValue FromInstance(PrtaInstance instance) =>
        new(PrtaValueKind.Object) { Instance = instance };

    /// <summary>池地址空间的指针（<c>POOL_ALLOC</c> 的返回值）。</summary>
    internal static PrtaValue FromPoolPointer(uint poolAddress, int offset) =>
        new(PrtaValueKind.Pointer)
        {
            Address = (uint)offset,
            AddressSpace = PrtaAddressSpace.Pool,
            PoolAddress = poolAddress,
        };

    /// <summary>新建空列表。</summary>
    public static PrtaValue NewList() => new(PrtaValueKind.List) { Items = [] };

    /// <summary>新建空映射（键按码点升序存放，15.11.2 的键序规定）。</summary>
    public static PrtaValue NewMap() =>
        new(PrtaValueKind.Map) { Entries = new SortedDictionary<string, PrtaValue>(StringComparer.Ordinal) };

    /// <summary>
    /// 值的文本序列化（15.11.2 的规范性表）。这是 <c>[[output:ID]]</c> 显示的唯一依据，
    /// 也是「同输入必同输出」的落点：格式里没有区域设置依赖。
    /// </summary>
    public string ToDisplayText()
    {
        var sb = new StringBuilder();
        AppendDisplay(sb, 0);
        return sb.ToString();
    }

    /// <summary>按类型逐条实现 15.11.2 的序列化，嵌套结构按缩进展开。</summary>
    private void AppendDisplay(StringBuilder sb, int indent)
    {
        switch (Kind)
        {
            case PrtaValueKind.Null:
                sb.Append("null");
                break;
            case PrtaValueKind.Boolean:
                sb.Append(Boolean ? "true" : "false");
                break;
            case PrtaValueKind.Integer:
                sb.Append(Integer.ToString(Invariant));
                break;
            case PrtaValueKind.Decimal:
                sb.Append(FormatScaled(Scaled));
                break;
            case PrtaValueKind.String:
                sb.Append(Text);
                break;
            case PrtaValueKind.List:
                AppendListDisplay(sb, indent);
                break;
            case PrtaValueKind.Map:
                AppendMapDisplay(sb, indent);
                break;
            case PrtaValueKind.Date:
                sb.Append(FormatDate(Date));
                break;
            case PrtaValueKind.Pointer:
                // 13.12.4：指针输出为 32 位无符号十进制数，不暴露宿主地址。
                sb.Append(Address.ToString(Invariant));
                break;
            case PrtaValueKind.Object:
                AppendObjectDisplay(sb, indent);
                break;
        }
    }

    private void AppendListDisplay(StringBuilder sb, int indent)
    {
        if (Items is not { Count: > 0 })
        {
            return;
        }

        for (var i = 0; i < Items.Count; i++)
        {
            if (i > 0)
            {
                sb.Append('\n');
            }

            sb.Append(' ', indent * 2);
            Items[i].AppendDisplay(sb, indent + 1);
        }
    }

    /// <summary>实例的可读序列化（13.13）：<c>类名{字段: 值, …}</c>，字段按声明顺序。</summary>
    private void AppendObjectDisplay(StringBuilder sb, int indent)
    {
        if (Instance is not { } instance)
        {
            sb.Append("null");
            return;
        }

        sb.Append(instance.Class.Name).Append('{');
        var first = true;
        foreach (var pair in instance.Values)
        {
            if (!first)
            {
                sb.Append(", ");
            }

            first = false;
            sb.Append(pair.Key).Append(": ");
            pair.Value.AppendDisplay(sb, indent + 1);
        }

        sb.Append('}');
    }

    private void AppendMapDisplay(StringBuilder sb, int indent)
    {
        if (Entries is not { Count: > 0 })
        {
            return;
        }

        var first = true;
        foreach (var pair in Entries)
        {
            if (!first)
            {
                sb.Append('\n');
            }

            first = false;
            sb.Append(' ', indent * 2).Append(pair.Key).Append(": ");
            pair.Value.AppendDisplay(sb, indent + 1);
        }
    }

    /// <summary>Decimal 的固定两位小数文本（如 <c>0.30</c>、<c>-0.05</c>）。</summary>
    public static string FormatScaled(BigInteger scaled)
    {
        var negative = scaled.Sign < 0;
        var magnitude = BigInteger.Abs(scaled);
        var whole = BigInteger.DivRem(magnitude, 100, out var fraction);
        var text = whole.ToString(Invariant) + "." + fraction.ToString("00", Invariant);
        return negative ? "-" + text : text;
    }

    /// <summary>Date 的日期时间文本：无时间部分时为 <c>YYYY-MM-DD</c>，否则带 <c>THH:MM[:SS]</c>。</summary>
    public static string FormatDate(DateTime value)
    {
        if (value.TimeOfDay == TimeSpan.Zero)
        {
            return value.ToString("yyyy-MM-dd", Invariant);
        }

        return value.Second == 0
            ? value.ToString("yyyy-MM-dd'T'HH:mm", Invariant)
            : value.ToString("yyyy-MM-dd'T'HH:mm:ss", Invariant);
    }

    /// <summary>真值判定（12.3）：假 = <c>false</c> / <c>null</c> / <c>0</c> / 空串 / 空列表 / 空映射。</summary>
    public bool IsTruthy() => Kind switch
    {
        PrtaValueKind.Null => false,
        PrtaValueKind.Boolean => Boolean,
        PrtaValueKind.Integer => Integer != 0,
        PrtaValueKind.Decimal => !Scaled.IsZero,
        PrtaValueKind.String => !string.IsNullOrEmpty(Text),
        PrtaValueKind.List => Items is { Count: > 0 },
        PrtaValueKind.Map => Entries is { Count: > 0 },
        PrtaValueKind.Pointer => Address != 0,

        // 13.13：空实例参与真值判定时为真。
        PrtaValueKind.Object => true,
        _ => true,
    };

    /// <summary>类型的规范名（诊断与错误信息用）。</summary>
    public string TypeName() => Kind switch
    {
        PrtaValueKind.Null => "Null",
        PrtaValueKind.Boolean => "Boolean",
        PrtaValueKind.Integer => "Integer",
        PrtaValueKind.Decimal => "Decimal",
        PrtaValueKind.String => "String",
        PrtaValueKind.List => "List",
        PrtaValueKind.Map => "Map",
        PrtaValueKind.Date => "Date",
        PrtaValueKind.Pointer => "Pointer",
        _ => "Object",
    };

    /// <inheritdoc />
    public override string ToString() => ToDisplayText();
}
