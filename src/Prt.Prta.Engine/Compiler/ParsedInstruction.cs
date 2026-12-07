namespace Prt.Prta.Engine.Compiler;

/// <summary>一条已解析的指令。</summary>
/// <param name="Opcode">操作码（普通指令名，或白名单函数的大写操作码）。</param>
/// <param name="Line">块体内 1 起的行号。</param>
/// <param name="Operands">操作数。</param>
/// <param name="VarName">仅 VAR：声明的名变量名。</param>
/// <param name="VarType">仅 VAR：类型标注（可空）。</param>
/// <param name="VarInit">仅 VAR：初始化器立即数（可空）。</param>
/// <param name="FuncName">白名单函数指令：对应的白名单函数原名（小写）；普通指令为 null。</param>
internal sealed record ParsedInstruction(
    string Opcode,
    int Line,
    IReadOnlyList<Operand> Operands,
    string? VarName,        // 仅 VAR：声明的名变量名
    string? VarType,        // 仅 VAR：类型标注（可空）
    Operand? VarInit,       // 仅 VAR：初始化器立即数（可空）
    string? FuncName = null);// 白名单函数指令：函数原名（小写）
