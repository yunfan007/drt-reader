using System.Text;
using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>签名解析结果（失败时抛 <see cref="PrtaCompileException"/>）。</summary>
internal static partial class PrtaParser
{
    private static int IndexOfTopLevel(string text, char target)
    {
        var inString = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && (i == 0 || text[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (c == target && !inString)
            {
                return i;
            }
        }

        return -1;
    }

    private static string NormalizeString(string literal)
    {
        // 去除首尾引号后做 ECMAScript 双引号字面量转义。
        var inner = literal[1..^1];
        var sb = new System.Text.StringBuilder(inner.Length + 2);
        sb.Append('"');
        foreach (var c in inner)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }
}
