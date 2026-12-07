namespace Prt.Prta.Engine.Runtime;

/// <summary>一次块调用的执行帧（13.11：16 个通用寄存器、8 个形参槽、名变量、堆栈槽、伪内存）。</summary>
internal sealed class PrtaFrame
{
    public PrtaFrame(int registerCount, int paramCount, int depth, PrtaRunOptions options)
    {
        Registers = new PrtaValue[registerCount];
        Parameters = new PrtaValue[paramCount];
        Array.Fill(Registers, PrtaValue.Null);
        Array.Fill(Parameters, PrtaValue.Null);
        Depth = depth;
        Memory = new PrtaMemory(depth, options);
    }

    /// <summary>通用寄存器 <c>r0</c>–<c>r15</c>，初值 <c>null</c>。</summary>
    public PrtaValue[] Registers { get; }

    /// <summary>形参槽 <c>p0</c>–<c>p7</c>。</summary>
    public PrtaValue[] Parameters { get; }

    /// <summary>名变量（VAR 声明与形参名绑定的落地处）。</summary>
    public Dictionary<string, PrtaValue> Locals { get; } = new(StringComparer.Ordinal);

    /// <summary>本帧堆栈槽。</summary>
    public List<PrtaValue> Stack { get; } = [];

    /// <summary>
    /// 方法帧的接收者实例（13.13、16.6.1）；运行块帧为 <c>null</c>。
    /// <para>
    /// 非 <c>null</c> 时，方法体内按字段名直接读写本类字段就靠它落地（<c>MUL 数值, 数值, 倍数</c>）。
    /// </para>
    /// </summary>
    public PrtaInstance? Receiver { get; set; }

    /// <summary>帧深（13.12.2 的 <c>d</c>）：块地址由它和分配序号共同确定。</summary>
    public int Depth { get; }

    /// <summary>本帧私有的伪内存（13.12）：帧返回即整表失效，跨帧不可见。</summary>
    public PrtaMemory Memory { get; }
}
