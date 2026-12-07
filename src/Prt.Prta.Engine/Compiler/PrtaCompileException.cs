namespace Prt.Prta.Engine.Compiler;

/// <summary>静态校验失败（携带全部诊断）。</summary>
public sealed class PrtaCompileException : Exception
{
    public PrtaCompileException(IReadOnlyList<PrtaDiagnostic> diagnostics)
        : base("PRTA 静态校验失败：" + diagnostics.Count + " 个问题。" + Environment.NewLine
               + string.Join(Environment.NewLine, diagnostics.Take(10).Select(d => "  " + d)))
    {
        Diagnostics = diagnostics;
    }

    public IReadOnlyList<PrtaDiagnostic> Diagnostics { get; }
}
