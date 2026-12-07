using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>段落（标准 8.2，CORE）。</summary>
public sealed class ParagraphBlock : PrtBlock
{
    public List<PrtInline> Inlines { get; } = new();
}
