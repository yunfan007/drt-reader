namespace Prt.Prta.Engine.Compiler;

/// <summary>操作数种类（第 6.5 节）。</summary>
internal enum OperandKind
{
    Register,    // r0–r15
    ParamSlot,   // p0–p7
    Named,       // 名变量（VAR 声明或形参名绑定）
    Immediate,   // 立即数
    PortRef,     // @name
    VarRef,      // $name
}
