using System.Text;

namespace Prt.Core.Text;

/// <summary>
/// 规范化后的源文本。负责按行切分、以及「字符偏移 ↔ 行/列」的双向换算，
/// 供错误报告输出「行号:列号」使用（《PRT 标准》14.4 节，行列均从 1 起）。
/// </summary>
public sealed class SourceText
{
    private readonly List<SourceLine> _lines;

    private SourceText(string text, List<SourceLine> lines)
    {
        Text = text;
        _lines = lines;
    }

    /// <summary>规范化（行尾统一为 LF）后的完整源文本。</summary>
    public string Text { get; }

    /// <summary>全部物理行。</summary>
    public IReadOnlyList<SourceLine> Lines => _lines;

    public int LineCount => _lines.Count;

    /// <summary>由任意文本构造 SourceText；CRLF 与 CR 均规范化为 LF。</summary>
    public static SourceText From(string? text)
    {
        text ??= string.Empty;

        // 5.1：解析前统一做 NFC 规范化。组合序列（如 e + U+0301）与预制字符（é）在
        // 码点计数、字符串比较、ID 匹配上必须是同一串；不做这一步，同样的文档在
        // 不同输入法下会得到不同的字节长度与不同的引用解析结果。
        text = text.Normalize(NormalizationForm.FormC);

        // 规范化行尾：先处理 CRLF，再处理单独的 CR，保证 LF 语义唯一。
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = new List<SourceLine>();
        var lineNumber = 1;

        var start = 0;
        for (var i = 0; i <= normalized.Length; i++)
        {
            if (i == normalized.Length || normalized[i] == '\n')
            {
                var lineText = normalized.Substring(start, i - start);
                lines.Add(new SourceLine(lineNumber, start, lineText));
                lineNumber++;
                start = i + 1;
            }
        }

        // 空文本也保证至少有一行，便于统一处理。
        if (lines.Count == 0)
        {
            lines.Add(new SourceLine(1, 0, string.Empty));
        }

        return new SourceText(normalized, lines);
    }

    /// <summary>按行号（从 1 起）取行；越界时钳制到有效范围。</summary>
    public SourceLine GetLine(int lineNumber)
    {
        if (lineNumber < 1)
        {
            lineNumber = 1;
        }
        if (lineNumber > _lines.Count)
        {
            lineNumber = _lines.Count;
        }
        return _lines[lineNumber - 1];
    }

    /// <summary>将字符偏移换算为「行号, 列号」（均从 1 起）。</summary>
    public (int Line, int Column) GetLineColumn(int offset)
    {
        if (offset < 0)
        {
            offset = 0;
        }
        if (offset > Text.Length)
        {
            offset = Text.Length;
        }

        // 线性扫描足够快（文档级别），且避免引入额外索引结构。
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            var line = _lines[i];
            if (offset >= line.Offset)
            {
                return (line.LineNumber, offset - line.Offset + 1);
            }
        }
        return (1, 1);
    }
}
