using System.Text;
using ICSharpCode.AvalonEdit.Document;

namespace Prt.App.Views;

// DrtSourceEditor 的源码编辑命令：切换行注释、复制当前行 / 选区、删除当前行。
// 每个命令都只调用一次 Document.Replace，天然形成单个撤销步骤，不产生中间态。
public partial class DrtSourceEditor
{
    /// <summary>切换所选行（或光标所在行）的 <c>//</c> 行注释；空行不参与判定也不被改写。</summary>
    public bool ToggleLineComment()
    {
        if (Document is null || !TryGetLineRange(out var first, out var last))
        {
            return false;
        }

        var allCommented = true;
        var hasContent = false;
        for (var number = first; number <= last; number++)
        {
            var text = GetLineText(Document.GetLineByNumber(number));
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            hasContent = true;
            if (!text.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                allCommented = false;
                break;
            }
        }

        if (!hasContent)
        {
            return false;
        }

        var hadSelection = SelectionLength > 0;
        var firstLine = Document.GetLineByNumber(first);
        var column = Math.Max(0, CaretOffset - firstLine.Offset);
        var replaced = TransformLines(first, last, line => allCommented
            ? Uncomment(line)
            : line.TrimStart().StartsWith("//", StringComparison.Ordinal) ? line : Comment(line));
        if (hadSelection)
        {
            SelectReplacedLines(first, replaced.Length);
        }
        else
        {
            // 无选区时只切换当前行注释，保持无选区状态，方便接着输入或再按快捷键。
            CaretOffset = firstLine.Offset + Math.Min(column, replaced.Length);
        }

        return true;
    }

    /// <summary>有选区时把选区原文紧接着复制一份；无选区时复制光标所在整行（含行尾）。</summary>
    public bool DuplicateSelectionOrLine()
    {
        if (Document is null)
        {
            return false;
        }

        if (SelectionLength > 0)
        {
            var start = SelectionStart;
            var length = SelectionLength;
            var copy = Document.GetText(start, length);
            Document.Insert(start + length, copy);
            Select(start + length, length);
            return true;
        }

        var line = Document.GetLineByOffset(CaretOffset);
        var lineText = Document.GetText(line);
        var column = CaretOffset - line.Offset;
        var delimiter = Document.GetText(line.EndOffset, line.DelimiterLength);

        if (delimiter.Length == 0)
        {
            // 文末最后一行没有行尾：先补换行再复制，否则两份会粘在同一行。
            delimiter = DetectNewLine();
            Document.Insert(line.EndOffset, delimiter + lineText);
            CaretOffset = line.EndOffset + delimiter.Length + column;
            return true;
        }

        var insertion = line.EndOffset + delimiter.Length;
        Document.Insert(insertion, lineText + delimiter);
        CaretOffset = insertion + column;
        return true;
    }

    /// <summary>删除光标所在行；有选区时删除覆盖到的全部整行。</summary>
    public bool DeleteCurrentLines()
    {
        if (Document is null || Document.TextLength == 0 || !TryGetLineRange(out var first, out var last))
        {
            return false;
        }

        var firstLine = Document.GetLineByNumber(first);
        var lastLine = Document.GetLineByNumber(last);
        var start = firstLine.Offset;
        var end = lastLine.EndOffset + lastLine.DelimiterLength;

        // 选区落到文末且最后一行没有行尾：连同上一行末尾的换行一起删，避免留下一个空行。
        if (lastLine.DelimiterLength == 0 && first > 1)
        {
            start = Document.GetLineByNumber(first - 1).EndOffset;
        }

        Document.Remove(start, end - start);
        CaretOffset = Math.Clamp(start, 0, Document.TextLength);
        return true;
    }

    private static string Comment(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return line;
        }

        var indent = 0;
        while (indent < line.Length && char.IsWhiteSpace(line[indent]))
        {
            indent++;
        }

        return line.Insert(indent, "// ");
    }

    private static string Uncomment(string line)
    {
        var indent = 0;
        while (indent < line.Length && char.IsWhiteSpace(line[indent]))
        {
            indent++;
        }

        if (indent + 1 >= line.Length || line[indent] != '/' || line[indent + 1] != '/')
        {
            return line;
        }

        var remove = 2;
        if (indent + 2 < line.Length && line[indent + 2] == ' ')
        {
            remove = 3;
        }

        return line.Remove(indent, remove);
    }

    /// <summary>把连续若干行逐行变换后一次性替换；只替换行内容，不用改动行尾符风格。</summary>
    private string TransformLines(int first, int last, Func<string, string> transform)
    {
        var builder = new StringBuilder();
        for (var number = first; number <= last; number++)
        {
            var line = Document!.GetLineByNumber(number);
            builder.Append(transform(GetLineText(line)));
            if (number < last)
            {
                builder.Append(Document.GetText(line.EndOffset, line.DelimiterLength));
            }
        }

        var firstLine = Document!.GetLineByNumber(first);
        var lastLine = Document.GetLineByNumber(last);
        var originalLength = lastLine.EndOffset - firstLine.Offset;
        var replaced = builder.ToString();
        Document.Replace(firstLine.Offset, originalLength, replaced);
        return replaced;
    }

    private void SelectReplacedLines(int first, int length)
    {
        if (Document is null)
        {
            return;
        }

        var start = Document.GetLineByNumber(first).Offset;
        Select(start, Math.Clamp(length, 0, Document.TextLength - start));
    }

    private bool TryGetLineRange(out int first, out int last)
    {
        first = 1;
        last = 1;
        if (Document is null)
        {
            return false;
        }

        if (SelectionLength <= 0)
        {
            var line = Document.GetLineByOffset(CaretOffset);
            first = last = line.LineNumber;
            return true;
        }

        var start = Math.Clamp(SelectionStart, 0, Document.TextLength);
        var end = Math.Clamp(SelectionStart + SelectionLength, 0, Document.TextLength);
        first = Document.GetLineByOffset(start).LineNumber;
        // 选区恰好停在下一行行首时，不把下一行算进来。
        last = Document.GetLineByOffset(end > start ? end - 1 : end).LineNumber;
        return true;
    }

    private string GetLineText(DocumentLine line)
        => Document?.GetText(line.Offset, line.Length) ?? string.Empty;

    private string DetectNewLine()
    {
        if (Document is not null)
        {
            for (var number = 1; number <= Document.LineCount; number++)
            {
                var line = Document.GetLineByNumber(number);
                if (line.DelimiterLength > 0)
                {
                    return Document.GetText(line.EndOffset, line.DelimiterLength);
                }
            }
        }

        return "\n";
    }
}