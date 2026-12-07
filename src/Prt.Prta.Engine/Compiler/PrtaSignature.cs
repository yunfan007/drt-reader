namespace Prt.Prta.Engine.Compiler;

/// <summary>解析后的签名（第 11 章）。</summary>
/// <param name="Identifier">书写在签名文本中的标识；<c>null</c> 表示未书写（块名恒取 <c>id</c>）。</param>
/// <param name="Params">形参表。</param>
/// <param name="ReturnType">返回类型；<c>null</c> 表示「未定」，不校验 <c>RETURN</c> 值。</param>
public sealed record PrtaSignature(string? Identifier, IReadOnlyList<PrtaParam> Params, string? ReturnType);
