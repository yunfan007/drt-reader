namespace Prt.Core.Syntax;

/// <summary>
/// 脚注 `^[注文]`（标准 7.2，EXT）。编号与脚注区排序在结构解析阶段按物理出现顺序确定。
/// </summary>
public sealed class FootnoteInline : PrtInline
{
    public string Content { get; set; } = string.Empty;

    /// <summary>结构解析阶段填充的脚注序号（从 1 起）；0 表示尚未分配。</summary>
    public int Number { get; set; }
}
