namespace Prt.Core;

/// <summary>引用目标种类（用于交叉引用默认文本的推导，标准 9.4）。</summary>
public enum ReferenceTargetKind
{
    Section,
    Figure,
    Table,
    Equation,
    Term,
    Alias,
}
