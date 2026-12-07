namespace Prt.Prta.Engine.Compiler;

/// <summary>VAR 声明记录（按声明顺序）。</summary>
internal sealed record VarDecl(string Name, string? Type, Operand? Init, int Line);
