namespace Prt.Core.Syntax;

/// <summary>行内节点基类（标准第 7 章）。</summary>
public abstract class PrtInline : PrtNode
{
    /// <summary>
    /// 节点在被解析行内文本中的源码区间（§5.1 映射层第 8 条），由行内解析器统一产出；
    /// <see langword="null"/> 表示尚未产出，消费方回退到现有逻辑。
    /// 普通文字节点（<see cref="TextInline"/>）不携带区间——其文字内容本身就是逐字源码。
    /// </summary>
    public InlineSpan? SourceSpan { get; set; }
}
