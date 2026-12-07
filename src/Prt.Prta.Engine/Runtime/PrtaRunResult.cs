using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>一次文档级 PRTA 执行的结果（端口序列 + 计算变量 + 诊断）。</summary>
public sealed class PrtaRunResult
{
    /// <summary>端口 id → 端口输出（按文档声明顺序）。</summary>
    public required IReadOnlyDictionary<string, PrtaPortOutput> Ports { get; init; }

    /// <summary>计算变量名 → 最终值（<c>EMIT $var</c> 的累积结果）。</summary>
    public required IReadOnlyDictionary<string, PrtaValue> Variables { get; init; }

    /// <summary>静态校验阶段的诊断；非空时未执行任何块。</summary>
    public required IReadOnlyList<PrtaDiagnostic> Diagnostics { get; init; }

    /// <summary>是否真的执行过（静态校验失败或未启用时为 <c>false</c>）。</summary>
    public required bool Executed { get; init; }

    /// <summary>运行期失败（首个失败块）；成功时为 <c>null</c>。</summary>
    public PrtaRunError? Error { get; init; }
}
