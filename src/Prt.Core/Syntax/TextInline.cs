namespace Prt.Core.Syntax;

/// <summary>纯文本字面量。</summary>
public sealed class TextInline : PrtInline
{
    public TextInline(string text) => Text = text;

    public string Text { get; }
}
