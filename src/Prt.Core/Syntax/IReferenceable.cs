namespace Prt.Core.Syntax;

/// <summary>
/// 可被交叉引用且带自动编号的块所实现的接口（标准 9.4）。
/// </summary>
public interface IReferenceable
{
    /// <summary>引用目标 id；为空表示该块不可被交叉引用。</summary>
    string? Id { get; }

    /// <summary>引用目标种类。</summary>
    ReferenceTargetKind TargetKind { get; }

    /// <summary>结构解析阶段填充的自动编号文本，如「第一章」「表1」「式(1)」。</summary>
    string? AssignedNumber { get; set; }

    /// <summary>用于默认引用文本回退的标题或题注。</summary>
    string? Caption { get; }
}
