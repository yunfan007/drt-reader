using Prt.Core.Syntax;

namespace Prt.Core.Structure;

/// <summary>脚注条目（标准 7.2）。编号与排序均按脚注在文档中的物理首次出现顺序确定。</summary>
public sealed class FootnoteEntry
{
    public FootnoteEntry(int number, string content)
    {
        Number = number;
        Content = content;
    }

    /// <summary>脚注序号（从 1 起）。</summary>
    public int Number { get; }

    /// <summary>脚注内容。</summary>
    public string Content { get; }

    /// <summary>引用次数（同一内容被多处引用时复用同一编号）。</summary>
    public int ReferenceCount { get; set; } = 1;
}
