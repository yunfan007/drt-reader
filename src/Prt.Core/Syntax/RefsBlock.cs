using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>引用注册表块（`::: refs`，标准 9.4，EXT）。</summary>
public sealed class RefsBlock : PrtBlock
{
    public List<RefEntry> Entries { get; } = new();
}
