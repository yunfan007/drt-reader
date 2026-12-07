namespace Prt.Prta.Engine.Compiler;

/// <summary>签名的形参。</summary>
/// <param name="Name">形参名（自动绑定为块内名变量）。</param>
/// <param name="Type">类型标注；<c>null</c> 表示「未定型」，不做静态类型检查。</param>
public sealed record PrtaParam(string Name, string? Type);
