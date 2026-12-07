namespace Prt.Prta.Engine.Compiler;

/// <summary>分类后的操作数。</summary>
internal readonly struct Operand
{
    public Operand(OperandKind kind, string text, string? detail = null)
    {
        Kind = kind;
        Text = text;
        Detail = detail;
    }

    /// <summary>种类。</summary>
    public OperandKind Kind { get; }

    /// <summary>原始书写（去除空白）。</summary>
    public string Text { get; }

    /// <summary>附加信息：寄存器/形参槽的下标、名变量名、端口/变量名、立即数归一化值。</summary>
    public string? Detail { get; }
}
