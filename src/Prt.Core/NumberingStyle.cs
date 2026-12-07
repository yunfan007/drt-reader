namespace Prt.Core;

/// <summary>章节编号样式（标准 9.2）。</summary>
public enum NumberingStyle
{
    /// <summary>默认：一级「第一章」，二级及以下 1.1 / 1.1.1。</summary>
    Mixed,
    /// <summary>一级「第一章」，二级「第X节」，三级「一、」。</summary>
    Cn,
    /// <summary>1 / 1.1 / 1.1.1。</summary>
    Arabic,
    /// <summary>I / I.1 / I.1.1。</summary>
    Roman,
    /// <summary>不编号。</summary>
    None,
}
