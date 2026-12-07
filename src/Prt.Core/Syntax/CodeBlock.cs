using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>代码块（标准 8.2，CORE）：三个反引号或三个波浪起止；内容不解析任何标记。</summary>
public sealed class CodeBlock : PrtBlock
{
    public string? Language { get; set; }

    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 起始围栏的标记字符（` 或 ~）与长度，由解析器在**识别围栏的那一次扫描**里记下
    /// （P4 收尾：围栏区间元数据）。
    /// <para>
    /// 为什么要交给解析器算：可视化编辑要在"正文里出现围栏行"时改用另一种标记写回
    ///（标准 8.2 / 8.7 按"行首三个同种字符"闭合，加长围栏并不能避让），
    /// 判断依据就是本块的标记字符。由写入方各自去 `TrimStart` 猜一次，迟早两处不一致。
    /// </para>
    /// </summary>
    public char FenceMarker { get; set; } = '`';

    /// <summary>起始围栏的长度（标准 8.2 要求至少 3 个）。</summary>
    public int FenceLength { get; set; } = 3;

    /// <summary>是否找到了结束围栏；<c>false</c> 表示该代码块一直到文末（严格模式下已报错）。</summary>
    public bool FenceClosed { get; set; } = true;
}
