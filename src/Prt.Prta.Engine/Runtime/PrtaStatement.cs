namespace Prt.Prta.Engine.Runtime;

/// <summary>结构化指令树的一个节点（IF / WHILE / 普通指令）。</summary>
/// <remarks>
/// 指令表在源码里是「平铺的行」，执行前必须先变成树：否则 <c>BREAK</c> / <c>CONTINUE</c> /
/// <c>ELSE</c> 的落点只能靠扫描跳转表算，嵌套一深就容易与 20.7 的结构化映射错位。
/// 树只有三种形态，配对错误由静态校验（<c>CheckControlFlow</c>）在生成前拦掉。
/// </remarks>
internal sealed class PrtaStatement
{
    /// <summary>语句形态。</summary>
    public enum Shape
    {
        /// <summary>一条普通指令。</summary>
        Simple,

        /// <summary><c>IF</c> 结构。</summary>
        If,

        /// <summary><c>WHILE</c> 结构。</summary>
        While,
    }

    public required Shape Kind { get; init; }

    /// <summary>本节点对应的指令（<c>IF</c> / <c>WHILE</c> 时为条件指令本身）。</summary>
    public required Compiler.ParsedInstruction Instruction { get; init; }

    /// <summary>条件为真时执行的语句（普通指令不使用）。</summary>
    public IReadOnlyList<PrtaStatement> Body { get; init; } = [];

    /// <summary><c>ELSE</c> 分支内的语句。</summary>
    public IReadOnlyList<PrtaStatement> ElseBody { get; init; } = [];
}
