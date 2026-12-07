namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 伪内存的布局常量（13.12.3.1）：固定尺寸与固定标记的**内置不可变整数常量**。
/// <para>
/// 它们是常量而不是指令、不占寄存器、不计步，也没有 <c>@</c> / <c>$</c> 前缀；
/// 作者可以写 <c>PTSIZE_DATE</c> 而不必手算 8，但手算同样合法。解析器把它们**内联**成整数立即数
/// （20.6 要求转译器按数值内联），因此它们既不能被赋值，也不会出现在变量表里。
/// </para>
/// </summary>
internal static class PrtaLayout
{
    /// <summary>句柄槽宽度。</summary>
    public const int SlotSize = 8;

    /// <summary>类型标记字节宽度。</summary>
    public const int TagSize = 1;

    /// <summary>字符串长度字段宽度。</summary>
    public const int StringLengthSize = 2;

    /// <summary>字符串头部宽度 = 标记 + 长度。</summary>
    public const int StringHeaderSize = TagSize + StringLengthSize;

    /// <summary>类型标记：String。</summary>
    public const byte TagString = 1;

    /// <summary>类型标记：Integer。</summary>
    public const byte TagInteger = 2;

    /// <summary>类型标记：Decimal。</summary>
    public const byte TagDecimal = 3;

    /// <summary>类型标记：Date。</summary>
    public const byte TagDate = 4;

    /// <summary>类型标记：Boolean。</summary>
    public const byte TagBoolean = 5;

    /// <summary>类型标记：List。</summary>
    public const byte TagList = 6;

    /// <summary>类型标记：Map。</summary>
    public const byte TagMap = 7;

    /// <summary>类型标记：Pointer。</summary>
    public const byte TagPointer = 8;

    /// <summary>类型标记：Object。</summary>
    public const byte TagObject = 9;

    /// <summary>地址上界（2³² − 1）。</summary>
    public const long AddressMax = 4294967295;

    /// <summary>对齐量上限。</summary>
    public const int AlignMax = 1024;

    private static readonly Dictionary<string, long> Constants = new(StringComparer.Ordinal)
    {
        ["PTSIZE_SLOT"] = SlotSize,
        ["PTSIZE_INTEGER"] = SlotSize,
        ["PTSIZE_DECIMAL"] = SlotSize,
        ["PTSIZE_DATE"] = SlotSize,
        ["PTSIZE_HANDLE"] = SlotSize,
        ["PTSIZE_BOOLEAN"] = 1,
        ["PTSIZE_NULL"] = 0,
        ["PTSIZE_TAG"] = TagSize,
        ["PTSIZE_STRLEN"] = StringLengthSize,
        ["PTSIZE_STRHEAD"] = StringHeaderSize,
        ["PTAGSIZE_STRING"] = StringHeaderSize,
        ["PTAG_STRING"] = TagString,
        ["PTAG_INTEGER"] = TagInteger,
        ["PTAG_DECIMAL"] = TagDecimal,
        ["PTAG_DATE"] = TagDate,
        ["PTAG_BOOLEAN"] = TagBoolean,
        ["PTAG_LIST"] = TagList,
        ["PTAG_MAP"] = TagMap,
        ["PTAG_POINTER"] = TagPointer,
        ["PTAG_OBJECT"] = TagObject,
        ["PTR_NULL"] = 0,
        ["PTR_MAX"] = AddressMax,
        ["PTR_ALIGN_MAX"] = AlignMax,
    };

    /// <summary>常量名清单（自检与文档对照用）。</summary>
    public static IReadOnlyDictionary<string, long> All => Constants;

    /// <summary>按名字取常量值；不是布局常量时返回 false。</summary>
    public static bool TryResolve(string name, out long value) => Constants.TryGetValue(name, out value);
}
