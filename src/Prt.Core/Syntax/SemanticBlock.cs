using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>语义块（标准 8.3；CORE 八类 + EXT 四类）。</summary>
public sealed class SemanticBlock : PrtBlock
{
    public SemanticKind Kind { get; set; }

    /// <summary>`definition` 的标题参数（被定义术语）。</summary>
    public string? Title { get; set; }

    public List<PrtBlock> Children { get; } = new();
}
