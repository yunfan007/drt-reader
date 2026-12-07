using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>摘要块（`::: summary`，标准 9.3，CORE）。</summary>
public sealed class SummaryBlock : PrtBlock
{
    public List<PrtBlock> Children { get; } = new();
}
