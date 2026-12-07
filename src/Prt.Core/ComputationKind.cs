namespace Prt.Core;

/// <summary>
/// 计算块类型（标准 8.6 / 第 11 章）。<see cref="Run"/> 与 <see cref="Func"/> 是标准定义的两种
/// 计算区（12.1：运行块与自编写函数）；其余三种不是标准构造，解析时就报 <c>PRT0021</c>。
/// </summary>
public enum ComputationKind
{
    Set,
    If,
    Loop,
    Run,

    /// <summary>自编写函数 <c>::: func 名称(形参名…)</c>（12.1、15.13.2）：只在 <c>CALL</c> 时执行。</summary>
    Func,
}
