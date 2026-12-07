namespace Prt.Core.Syntax;

/// <summary>行内公式（`[[math:…]]`，标准 8.4）。源码按 LaTeX 最小子集渲染。</summary>
public sealed class MathInline : PrtInline
{
    public string Source { get; set; } = string.Empty;
}
