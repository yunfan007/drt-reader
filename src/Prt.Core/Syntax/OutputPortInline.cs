namespace Prt.Core.Syntax;

/// <summary>
/// 输出端口声明 <c>[[output:ID]]</c>（标准 15.2）：既是端口声明，也是值的**就地显示位置**。
/// <para>
/// **为什么是独立节点而不是直接写成字面量**：一个端口要有「未执行 → 空 → 单值 → 多值 → 失败」
/// 五种显示形态（15.11.2），而解析阶段还不知道执行结果。若解析时就把 <c>output:ID</c> 压成
/// 字面量，执行阶段再想回填就只能改渲染器的字符串——那条路没法表达「这个位置属于端口 ID」，
/// 而重复声明检查、端口写序检查（15.4）全都依赖这条归属关系。
/// </para>
/// <para>
/// 计算未启用时，行内解析器**不会**产生本节点，而是按 11.2 降级为 <c>output:ID</c> 原文。
/// </para>
/// </summary>
public sealed class OutputPortInline : PrtInline
{
    public OutputPortInline(string portId) => PortId = portId;

    /// <summary>端口 id（文档作用域唯一，15.2）。</summary>
    public string PortId { get; }

    /// <summary>
    /// 是否是对**计算变量**的呈现（<c>[[output:$name]]</c>，15.2）：这类指令只读变量当前值，
    /// 不是 <c>EMIT</c> 可寻址的端口，也不参与端口重名检查。
    /// </summary>
    public bool IsVariable => PortId.Length > 1 && PortId[0] == '$';

    /// <summary>变量名（不带 <c>$</c>）；非变量引用时等于 <see cref="PortId"/>。</summary>
    public string VariableName => IsVariable ? PortId[1..] : PortId;

    /// <summary><c>display="…"</c> 属性的原文；本实现不解释显示样式，仅保留以便回写。</summary>
    public string? Display { get; set; }

    /// <summary>是否已由计算阶段回填（<c>false</c> 时按降级原文显示）。</summary>
    public bool Executed { get; set; }

    /// <summary>
    /// 就地显示的文本（15.11.2）：空列表为 <c>""</c>、单值为该值、多值每值一行、失败为 <c>[错误] …</c>。
    /// </summary>
    public string? Value { get; set; }
}
