using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>引用块（标准 8.2，CORE）：`&gt; `。</summary>
public sealed class QuoteBlock : PrtBlock
{
    public List<PrtBlock> Children { get; } = new();
}
