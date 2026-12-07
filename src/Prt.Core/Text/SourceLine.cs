namespace Prt.Core.Text;

/// <summary>
/// 源文本中的一个物理行。行号从 1 起，Offset 为该行首字符在规范化文本中的字符偏移。
/// 对应《PRT 标准》6.1 节：行分隔符 CRLF/CR/LF 均视为行尾，解析前统一规范化为 LF。
/// </summary>
public sealed class SourceLine
{
    public SourceLine(int lineNumber, int offset, string text)
    {
        LineNumber = lineNumber;
        Offset = offset;
        Text = text;
    }

    /// <summary>行号（从 1 起）。</summary>
    public int LineNumber { get; }

    /// <summary>该行首字符在规范化文本中的字符偏移。</summary>
    public int Offset { get; }

    /// <summary>该行文本（不含行尾符）。</summary>
    public string Text { get; }

    /// <summary>该行结束位置的字符偏移（不含行尾符）。</summary>
    public int End => Offset + Text.Length;

    /// <summary>该行是否为空白行（仅含空白字符）。</summary>
    public bool IsBlank => Text.Trim().Length == 0;

    /// <summary>返回从 <paramref name="column"/>（从 1 起）开始的子串。</summary>
    public string SliceFrom(int column)
    {
        var index = column - 1;
        if (index <= 0)
        {
            return Text;
        }
        return index >= Text.Length ? string.Empty : Text[index..];
    }
}
