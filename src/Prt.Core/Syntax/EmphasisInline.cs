namespace Prt.Core.Syntax;

/// <summary>强调：加粗 / 斜体 / 加粗斜体（标准 7.1）。</summary>
public sealed class EmphasisInline : PrtInline
{
    public bool Bold { get; set; }

    public bool Italic { get; set; }

    public List<PrtInline> Children { get; } = new();
}
