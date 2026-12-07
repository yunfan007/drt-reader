using Prt.Prta.Engine.Compiler;

namespace Prt.Core.Computation;

/// <summary>
/// 一个运行块条目：引擎侧的块对象 + 它在 PRT 源文档里的起始行（诊断落点用）。
/// </summary>
/// <param name="Block">交给 <see cref="Prt.Prta.Engine.Runtime.PrtaRunner"/> 的块。</param>
/// <param name="Line">围栏行在源文档中的行号。</param>
internal sealed record RunBlockEntry(PrtaBlock Block, int Line);
