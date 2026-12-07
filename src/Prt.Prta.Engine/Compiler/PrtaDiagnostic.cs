namespace Prt.Prta.Engine.Compiler;

/// <summary>诊断（附录 C 错误码）。</summary>
/// <param name="Code">错误码，如 <c>E_LEX</c> / <c>E_SIGNATURE</c> / <c>E_OUTPUT</c> / <c>E_UI</c> / <c>E_TYPE</c>。</param>
/// <param name="BlockId">所属运行块的 id。</param>
/// <param name="Line">块体内 1 起的行号；0 表示块级或文档级问题。</param>
/// <param name="Message">通俗描述。</param>
public sealed record PrtaDiagnostic(string Code, string BlockId, int Line, string Message)
{
    public override string ToString() =>
        Line > 0 ? $"[{Code}] 块 {BlockId} 第 {Line} 行：{Message}" : $"[{Code}] 块 {BlockId}：{Message}";
}
