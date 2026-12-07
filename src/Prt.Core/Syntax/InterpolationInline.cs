namespace Prt.Core.Syntax;

/// <summary>
/// 内联插值 `{{ 表达式 }}`（标准 11.1，COMP）。
/// 【COMP 不支持】本实现不进行求值，渲染时按标准第 13 章降级为原文 `{{ … }}`。
/// </summary>
public sealed class InterpolationInline : PrtInline
{
    public InterpolationInline(string raw)
    {
        Raw = raw;
    }

    /// <summary>花括号内部的原始表达式文本（含原有空白）。</summary>
    public string Raw { get; }

    /// <summary>降级输出文本：`{{` + 原始内容 + `}}`。</summary>
    public string LiteralText => "{{" + Raw + "}}";
}
