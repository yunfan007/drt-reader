namespace Prt.Core.Syntax;

/// <summary>行内代码 `` `…` ``（标准 7.1）。内容不解析任何其他标记。</summary>
public sealed class CodeInline : PrtInline
{
    public CodeInline(string text) => Text = text;

    public string Text { get; }
}
