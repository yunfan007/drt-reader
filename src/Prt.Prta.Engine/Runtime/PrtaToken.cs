namespace Prt.Prta.Engine.Runtime;

/// <summary>一个词法单元：类别与原文。</summary>
internal readonly record struct Token(TokenKind Kind, string Text);
