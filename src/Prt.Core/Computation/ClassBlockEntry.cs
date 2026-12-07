using Prt.Prta.Engine.Compiler;

namespace Prt.Core.Computation;

/// <summary>
/// 一个类声明块：交给引擎的类来源 + 它在 PRT 源文档里的起始行（诊断落点用）。
/// </summary>
/// <param name="Source">块体与类名。</param>
/// <param name="Line">围栏行在源文档中的行号（1 起）。</param>
internal sealed record ClassBlockEntry(PrtaClassSource Source, int Line);
