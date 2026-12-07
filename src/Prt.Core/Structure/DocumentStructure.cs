namespace Prt.Core.Structure;

using Prt.Core.Syntax;

/// <summary>文档结构解析结果：目录、脚注等派生信息。</summary>
public sealed class DocumentStructure
{
    public List<TocEntry> Toc { get; } = new();

    public List<FootnoteEntry> Footnotes { get; } = new();

    /// <summary>按脚注内容索引，用于复用同一编号（标准 7.2）。</summary>
    private readonly Dictionary<string, FootnoteEntry> _footnoteByContent = new(StringComparer.Ordinal);

    /// <summary>登记脚注并返回其编号；同一内容复用同一编号。</summary>
    public int RegisterFootnote(string content)
    {
        if (_footnoteByContent.TryGetValue(content, out var existing))
        {
            existing.ReferenceCount++;
            return existing.Number;
        }
        var entry = new FootnoteEntry(Footnotes.Count + 1, content);
        Footnotes.Add(entry);
        _footnoteByContent[content] = entry;
        return entry.Number;
    }
}
