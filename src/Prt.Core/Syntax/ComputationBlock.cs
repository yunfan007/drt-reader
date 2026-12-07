using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>
/// 计算块（`::: set` / `::: if` / `::: loop` / `::: run`，标准 8.6、第 11 章，COMP）。
/// <para>
/// **只有 `::: run` 是标准定义的计算区**。`set` / `if` / `loop` 遇到即报 `PRT0021`
/// （12 章首「唯一计算原则」），本节点只为把它们原样保留成源码、让渲染器仍能显示那段文本，
/// 二者都不会被执行。
/// </para>
/// </summary>
public sealed class ComputationBlock : PrtBlock
{
    public ComputationKind Kind { get; set; }

    /// <summary>完整的源码文本（含首行与结束行）。</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>首行冒号后的参数部分（如 `分数 = 85` 或 `i in 1..3`）。</summary>
    public string Header { get; set; } = string.Empty;
}
