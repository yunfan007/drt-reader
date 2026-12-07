namespace Prt.Prta.Engine.Runtime;

/// <summary>语句序列执行完之后的控制去向（结构化控制流的收敛点）。</summary>
internal enum PrtaFlowKind
{
    /// <summary>正常继续。</summary>
    Normal,

    /// <summary>跳出最内层 <c>WHILE</c>。</summary>
    Break,

    /// <summary>回到最内层 <c>WHILE</c> 的条件重求值。</summary>
    Continue,

    /// <summary>从本块返回（携带返回值）。</summary>
    Return,

    /// <summary>终止本程序的执行（<c>HALT</c>，不携带返回值）。</summary>
    Halt,
}
