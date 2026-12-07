using Prt.Core.Syntax;

namespace Prt.Core.Rendering;

/// <summary>命名色文本查找（避免各处重复实现字符串→枚举映射）。</summary>
internal static class NamedColorLookup
{
    public static bool TryResolve(string text, out NamedColor color)
        => Parsing.ParsingHelpers.TryParseNamedColor(text, out color);
}
