using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>章节（`::: section`，标准 9.2，EXT）。可嵌套以表达层级。</summary>
public sealed class SectionBlock : PrtBlock, IReferenceable
{
    public string? Id { get; set; }

    public string? Title { get; set; }

    public NumberingStyle? Numeration { get; set; }

    /// <summary>是否进入目录，默认 true。</summary>
    public bool IncludeInToc { get; set; } = true;

    public List<PrtBlock> Children { get; } = new();

    /// <summary>块头显示的自动编号（如「第一章」）。</summary>
    public string? AssignedNumber { get; set; }

    /// <summary>编号计数快照（用于推导 `[[ref]]` 默认文本，标准 9.4）。</summary>
    public int[]? NumberCounters { get; set; }

    /// <summary>该章节生效的编号样式。</summary>
    public NumberingStyle EffectiveStyle { get; set; } = NumberingStyle.Mixed;

    /// <summary>该章节在编号层级中的深度（从 1 起）。</summary>
    public int NumberLevel { get; set; }

    public ReferenceTargetKind TargetKind => ReferenceTargetKind.Section;

    string? IReferenceable.Caption => Title;
}
