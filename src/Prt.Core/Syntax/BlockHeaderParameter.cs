namespace Prt.Core.Syntax;

/// <summary>
/// 块头行（`::: 类型名 参数…`）上的**一处区间**：参数名与取值都以**行内下标**给出
/// （相对该行文本，不是整篇绝对下标）。
/// <para>
/// 只有解析器算一次（见 <c>ParsingHelpers.ParseFenceLine</c>），别的层不再用字符串反扫定位——
/// 反扫会命中别的值的子串（`fig-1` 里的 `id`）、会与解析器各扫各的，且扫不出来就只能拒绝。
/// </para>
/// </summary>
public sealed class BlockHeaderParameter
{
    /// <summary>参数名（**原样大小写**，比较时忽略大小写）；自由文本项为空串。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>`name=` 中 `name` 的起始下标。</summary>
    public int NameStart { get; init; }

    /// <summary>取值起始下标（引号值时指引号**之内**的第一个字符）。</summary>
    public int ValueStart { get; init; }

    /// <summary>取值长度（两侧引号不计入）。</summary>
    public int ValueLength { get; init; }

    /// <summary>取值是否被一对 `"` 括起（标准 8.1：只有 `"` 是引号，`'` 属于值本身）。</summary>
    public bool Quoted { get; init; }

    /// <summary>是否为裸标志（`toc` 这种没有 `=` 的写法，等价于 `toc=true`）。</summary>
    public bool IsFlag { get; init; }

    /// <summary>是否为块头尾部的自由文本（`::: section 我的标题`）。</summary>
    public bool IsFreeText { get; init; }

    /// <summary>
    /// 双引号未闭合。参数确实存在（解析器会取到行尾），但**位置不猜**——
    /// 读取侧据此给出"引号未闭合"的可读原因，而不是把值定位到别处去。
    /// </summary>
    public bool IsUnterminated { get; init; }

    /// <summary>取值区间是否可用（裸标志与未闭合引号都没有可定位的取值）。</summary>
    public bool HasValue => !IsFlag && !IsUnterminated;

    /// <summary>取值结尾下标（不含）。</summary>
    public int ValueEnd => ValueStart + ValueLength;
}
