using System.Text;
using System.Text.RegularExpressions;

namespace Prt.Core.Import;

/// <summary>
/// HTML → PRT 的轻量导入器：把浏览器另存 / Word 导出的 HTML 转成 PRT 文本。
/// <para>
/// 目标是把「常见文档型 HTML」转成结构对等的 PRT：标题、段落、列表、引用、
/// 代码块、表格、分隔线，以及行内的粗体 / 斜体 / 删除线 / 行内代码 / 链接 / 图片。
/// 无法识别的标签按容器处理（保留其内的文字），<c>script</c> / <c>style</c> / 注释一律丢弃。
/// </para>
/// <para>
/// 输出是完整可保存、可解析的 PRT 源文本：首行固定为 <c>&lt;DocType=DRT&gt;</c>，未做任何求值。
/// </para>
/// </summary>
public static partial class HtmlImporter
{
    private const string DocumentHeader = "<DocType=DRT>";

    private static readonly Regex DropBlocks = new(
        "<(script|style|noscript|head|iframe|svg|canvas|form|button|input)\\b[^>]*>.*?</\\1\\s*>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DropSelfClosing = new(
        "<(meta|link|base|input)\\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Comment = new("<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TitleTag = new(
        "<title\\b[^>]*>(.*?)</title\\s*>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Token = new(
        "<[^>]+>|[^<]+",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Whitespace = new("\\s+", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Entities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["&amp;"] = "&",
        ["&lt;"] = "<",
        ["&gt;"] = ">",
        ["&quot;"] = "\"",
        ["&apos;"] = "'",
        ["&#39;"] = "'",
        ["&nbsp;"] = " ",
        ["&ensp;"] = " ",
        ["&emsp;"] = " ",
        ["&thinsp;"] = " ",
        ["&mdash;"] = "—",
        ["&ndash;"] = "–",
        ["&hellip;"] = "…",
        ["&middot;"] = "·",
        ["&bull;"] = "•",
        ["&times;"] = "×",
        ["&divide;"] = "÷",
        ["&plusmn;"] = "±",
        ["&deg;"] = "°",
        ["&minus;"] = "−",
        ["&laquo;"] = "«",
        ["&raquo;"] = "»",
        ["&ldquo;"] = "“",
        ["&rdquo;"] = "”",
        ["&lsquo;"] = "‘",
        ["&rsquo;"] = "’",
        ["&copy;"] = "©",
        ["&reg;"] = "®",
        ["&trade;"] = "™",
        ["&sect;"] = "§",
        ["&para;"] = "¶",
        ["&euro;"] = "€",
        ["&pound;"] = "£",
        ["&yen;"] = "¥",
    };

    /// <summary>把 HTML 文本转换为完整 PRT 文本（首行带文档声明）。</summary>
    public static string Convert(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return DocumentHeader + "\n";
        }

        var title = TitleTag.Match(html) is { Success: true } titleMatch
            ? Decode(StripTags(titleMatch.Groups[1].Value)).Trim()
            : string.Empty;

        var body = html;
        var bodyMatch = Regex.Match(html, "<body\\b[^>]*>(.*)</body\\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (bodyMatch.Success)
        {
            body = bodyMatch.Groups[1].Value;
        }

        body = Comment.Replace(body, string.Empty);
        body = DropBlocks.Replace(body, string.Empty);
        body = DropSelfClosing.Replace(body, " ");

        var writer = new PrtWriter();
        foreach (Match token in Token.Matches(body))
        {
            var text = token.Value;
            if (text.StartsWith('<'))
            {
                writer.HandleTag(text);
            }
            else
            {
                writer.HandleText(text);
            }
        }

        var content = writer.Finish();
        var output = new StringBuilder();
        output.Append(DocumentHeader).Append("\n\n");
        if (title.Length > 0 && !StartsWithHeading(content, title))
        {
            output.Append("# ").Append(title).Append("\n\n");
        }

        output.Append(content);
        return output.ToString().TrimEnd() + "\n";
    }

    private static string StripTags(string text) => Regex.Replace(text, "<[^>]+>", string.Empty);

    private static bool StartsWithHeading(string content, string title)
    {
        if (!content.StartsWith("# ", StringComparison.Ordinal))
        {
            return false;
        }

        var end = content.IndexOf('\n', StringComparison.Ordinal);
        var first = end < 0 ? content : content[..end];
        return string.Equals(first[2..].Trim(), title, StringComparison.Ordinal);
    }

    private static string Decode(string text)
    {
        if (text.IndexOf('&', StringComparison.Ordinal) < 0)
        {
            return text;
        }

        var result = text;
        foreach (var pair in Entities)
        {
            result = result.Replace(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase);
        }

        // 数字实体：&#123; / &#x1F4A1;。越界或代理区码点保留原文，不让坏 HTML 抛异常。
        result = Regex.Replace(result, "&#(\\d+);", m =>
        {
            var code = int.TryParse(m.Groups[1].Value, out var value) ? value : -1;
            return IsScalar(code) ? char.ConvertFromUtf32(code) : m.Value;
        });
        result = Regex.Replace(result, "&#x([0-9a-fA-F]+);", m =>
        {
            var code = int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var value)
                ? value
                : -1;
            return IsScalar(code) ? char.ConvertFromUtf32(code) : m.Value;
        });
        return result;
    }

    private static bool IsScalar(int code) => code is >= 0 and <= 0x10FFFF && (code < 0xD800 || code > 0xDFFF);
}

