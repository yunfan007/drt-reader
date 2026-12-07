namespace Prt.Core.Syntax;

/// <summary>
/// 日期字面量 `@YYYY-MM-DD[...]`（标准 11.2.2，COMP）。
/// 【COMP 不支持】不解析为日期值，按 6.2/6.4 节「字面输出」处理。
/// </summary>
public sealed class DateLiteralInline : PrtInline
{
    public DateLiteralInline(string text) => Text = text;

    public string Text { get; }
}
