using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>元数据块（`::: meta`，标准 9.1，CORE）。</summary>
public sealed class MetaBlock : PrtBlock
{
    public PrtMetadata Metadata { get; set; } = new();
}
