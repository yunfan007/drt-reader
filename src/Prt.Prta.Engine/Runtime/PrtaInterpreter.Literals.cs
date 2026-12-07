using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 解释器侧对立即数解码的入口：实现统一在 <see cref="PrtaLiterals"/>（类字段初值走同一份）。
/// </summary>
internal sealed partial class PrtaInterpreter
{
    private static PrtaValue DecodeImmediate(Operand operand) => PrtaLiterals.Decode(operand);
}
