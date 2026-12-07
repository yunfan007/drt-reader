namespace Prt.Core.Syntax;

/// <summary>交叉引用 `[[ref:目标ID|显示名]]`（标准 9.4，EXT）。</summary>
public sealed class RefInline : PrtInline
{
    public string TargetId { get; set; } = string.Empty;

    /// <summary>自定义显示文本；为空时使用目标的自动编号。</summary>
    public string? DisplayText { get; set; }

    /// <summary>结构解析阶段填充的最终显示文本。</summary>
    public string? ResolvedText { get; set; }

    /// <summary>结构解析阶段填充的目标块（可为空表示未登记）。</summary>
    public IReferenceable? ResolvedTarget { get; set; }
}
