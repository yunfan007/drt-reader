namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// PRTA 求值环境的封闭类型集合（《DRT 标准》12.2 与 13.12、13.13）。
/// <para>
/// <c>Pointer</c> 由伪内存指令 <c>MEM_ALLOC</c> / <c>POOL_ALLOC</c> 产生（13.12），
/// <c>Object</c> 由类实例指令 <c>NEW</c> 产生（13.13）；两者都不是字面量可写的类型。
/// </para>
/// </summary>
public enum PrtaValueKind
{
    /// <summary>空值。</summary>
    Null,

    /// <summary>布尔。</summary>
    Boolean,

    /// <summary>64 位有符号整数。</summary>
    Integer,

    /// <summary>十进制定点数：内部整数 × 10²（12.2.1）。</summary>
    Decimal,

    /// <summary>字符串。</summary>
    String,

    /// <summary>有序列表。</summary>
    List,

    /// <summary>映射（键为字符串）。</summary>
    Map,

    /// <summary>日期时间值（无时区，12.2.2）。</summary>
    Date,

    /// <summary>指针：32 位无符号地址（13.12.1）。</summary>
    Pointer,

    /// <summary>类实例的引用（13.13）。</summary>
    Object,
}
