namespace Prt.Core.Syntax;

/// <summary>
/// 无法识别、按字面输出的行内片段（降级路径）。例如未登记的指令、写坏的成对标记。
/// </summary>
public sealed class LiteralInline : PrtInline
{
    public LiteralInline(string text) => Text = text;

    public string Text { get; }
}
