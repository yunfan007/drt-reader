using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>一个方法声明：名字、形参名表、源代码行，以及分析后的指令。</summary>
internal sealed class PrtaMethod
{
    public PrtaMethod(string name, List<string> parameters, List<string> bodyLines, int line)
    {
        Name = name;
        Parameters = parameters;
        BodyLines = bodyLines;
        Line = line;
    }

    /// <summary>方法名。</summary>
    public string Name { get; }

    /// <summary>形参名（最多 8 个，对应形参槽 <c>p0</c>–<c>p7</c>）。</summary>
    public List<string> Parameters { get; }

    /// <summary>方法体源码行（不含围栏）。</summary>
    public List<string> BodyLines { get; }

    /// <summary>方法围栏所在行（相对类块首行的偏移）。</summary>
    public int Line { get; }

    /// <summary>分析结果（形参绑定、名变量、指令表）。</summary>
    public BlockAnalysis? Analysis { get; set; }
}
