using Prt.Core.Syntax;

namespace Prt.Core.Computation;

/// <summary>
/// 一处端口声明：节点本身 + 它所在的源文档行号（用于 15.4「写入不得早于声明」的排序）。
/// </summary>
/// <param name="Node">端口节点。</param>
/// <param name="Line">声明所在行（1 起）。</param>
internal sealed record PortDeclaration(OutputPortInline Node, int Line);
