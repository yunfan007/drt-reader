using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>文档根节点。</summary>
public sealed class DocumentBlock : PrtBlock
{
    public List<PrtBlock> Children { get; } = new();
}
