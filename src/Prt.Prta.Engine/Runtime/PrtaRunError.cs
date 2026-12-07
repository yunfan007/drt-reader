namespace Prt.Prta.Engine.Runtime;

/// <summary>一次运行失败的记录（附录 C 错误码 + 15.11.3 的显示形态）。</summary>
/// <param name="Code">错误码，如 <c>E_NUM</c>。</param>
/// <param name="Message">通俗描述。</param>
/// <param name="BlockId">出错块 id。</param>
/// <param name="Line">块体内 1 起的行号；0 表示块级问题。</param>
public sealed record PrtaRunError(string Code, string Message, string BlockId, int Line)
{
    /// <summary>15.11.3 规定的显示形态：<c>[错误] E_NUM: 除数为零</c>。</summary>
    public string DisplayText => $"[错误] {Code}: {Message}";

    /// <inheritdoc />
    public override string ToString() =>
        Line > 0 ? $"{DisplayText}（块 {BlockId} 第 {Line} 行）" : $"{DisplayText}（块 {BlockId}）";
}
