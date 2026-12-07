namespace Prt.Core.Syntax;

/// <summary>块级节点基类（标准第 8 章）。</summary>
public abstract class PrtBlock : PrtNode
{
    /// <summary>
    /// **块头区间元数据**（映射层，P0.1）：解析器识别 opener 时顺手算出，读取 / 写入两侧都问它。
    /// <para>
    /// <c>null</c> 表示"本块没有块头，或该块类型尚未产出区间"——读取侧据此回退到现场扫描，
    /// 所以未挂元数据的块类型行为与今天逐字相同（迁移可以分批上线）。
    /// </para>
    /// <para>
    /// 名字不是 <c>Header</c>：计算块（<see cref="ComputationBlock"/>）已用 <c>Header</c> 表示
    /// "围栏行的原始头部文本"，同名会把那份文本遮住。
    /// </para>
    /// </summary>
    public BlockHeaderSpan? BlockHeader { get; set; }
}
