using System.Text;
using Prt.Core.Editing;
using Prt.Core.Structure;
using Prt.Core.Syntax;

namespace Prt.Core.Export;

/// <summary>
/// 全量 AST 权威序列化器：把一份已解析的 <see cref="PrtDocument"/>（语法树 + 元数据 + 引用 + 主题）整篇
/// 规范化重生成 PRT 源码文本。
/// <para>
/// 这是「方向 4（全量 AST 权威序列化）」的核心：结构化编辑只改 AST，再由本类把整篇文档回落成源码。
/// 与「在源码上做区间补丁」的旧模型不同，这里是「AST → 源码」的单向权威发射器——只要重生成结果能
    /// 干净地回读解析（见调用方自检的回读校验门），就可以放心整体替换文档文本。
    /// </para>
    /// <para>
/// 输出即解析器可接受的规范形态：顶层块间用空行分隔，围栏块「开始行 / 内容 / 结束行」，引用每行加
/// <c>&gt; </c>，缩进块（列表子块）用两空格。行内字面量经 <see cref="InlineEscape"/> 转义，保证回读后
/// 字符身份不变。</para>
/// </summary>
public static partial class PrtSourceSerializer
{
    private static void AppendEquation(StringBuilder builder, EquationBlock equation)
    {
        var args = new List<string> { "equation" };
        if (!string.IsNullOrEmpty(equation.Id))
        {
            args.Add("id" + "=\"" + equation.Id + "\"");
        }

        if (!string.IsNullOrEmpty(equation.Caption))
        {
            args.Add("caption=\"" + equation.Caption + "\"");
        }

        builder.Append("::: ").Append(string.Join(" ", args)).Append('\n');
        builder.Append(equation.Source.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n'));
        builder.Append("\n::: end equation");
    }

    private static void AppendUnknown(StringBuilder builder, UnknownBlock unknown)
    {
        // 未知块回落到原始文本以保内容不丢；无原始文本则按「围栏 + 正文」尝试重建。
        if (unknown.RawText is { Length: > 0 } raw)
        {
            builder.Append(raw);
            return;
        }

        builder.Append(":::").Append(unknown.TypeName).Append('\n');
        builder.Append(unknown.Body.TrimEnd('\n'));
        builder.Append("\n:::");
    }

    // ─────────────────────────────── meta / refs / theme ───────────────────────────────

    /// <summary>文档级样式块（标准 8.5）：块体原文原样回写，编辑保存不丢样式声明。</summary>
    private static void AppendDocumentStyle(StringBuilder builder, DocumentStyleBlock style)
    {
        builder.Append("::: style\n");
        if (style.RawBody.Length > 0)
        {
            builder.Append(style.RawBody).Append('\n');
        }

        builder.Append("::: end style\n");
    }

    private static void AppendMeta(StringBuilder builder, PrtMetadata metadata)
    {
        builder.Append("::: meta");

        void Field(string key, string? value)
        {
            if (value is null)
            {
                return;
            }

            builder.Append('\n');
            builder.Append(key).Append(": ").Append(value);
        }

        Field("title", metadata.Title);
        Field("subtitle", metadata.Subtitle);
        foreach (var author in metadata.Authors)
        {
            Field("author", author);
        }

        Field("version", metadata.Version);
        Field("date", metadata.Date);
        Field("timezone", metadata.Timezone);
        Field("lang", metadata.Language);
        Field("theme", metadata.Theme);
        foreach (var tag in metadata.Tags)
        {
            Field("tags", tag);
        }

        Field("toc", metadata.Toc is null ? null : (metadata.Toc.Value ? "true" : "false"));
        Field("numeration", metadata.Numeration is { } n ? n.ToString().ToLowerInvariant() : null);
        Field("page", metadata.Page);
        Field("margin", metadata.Margin);
        Field("strict", metadata.Strict is null ? null : (metadata.Strict.Value ? "true" : "false"));

        if (metadata.Glossary.Count > 0)
        {
            builder.Append('\n').Append("glossary: ");
            builder.Append(
                string.Join(
                    "; ",
                    metadata.Glossary.Select(e => e.Term + ": " + e.Definition)));
        }

        foreach (var (key, value) in metadata.Custom)
        {
            builder.Append('\n').Append("custom.").Append(key).Append(": ").Append(value);
        }

        builder.Append("\n::: end meta");
    }

    private static void AppendRefs(StringBuilder builder, RefsBlock refs)
    {
        builder.Append("::: refs");
        foreach (var entry in refs.Entries)
        {
            builder.Append('\n').Append(entry.Alias).Append(" = ").Append(entry.TargetId);
            if (!string.IsNullOrEmpty(entry.DefaultDisplay))
            {
                builder.Append(' ').Append('"').Append(entry.DefaultDisplay).Append('"');
            }
        }

        builder.Append("\n::: end refs");
    }

    private static void AppendTheme(StringBuilder builder, ThemeBlock theme)
    {
        var args = new List<string> { "theme" };
        if (!string.IsNullOrEmpty(theme.Name))
        {
            args.Add("name=\"" + theme.Name + "\"");
        }

        if (!string.IsNullOrEmpty(theme.Base))
        {
            args.Add("base=\"" + theme.Base + "\"");
        }

        builder.Append("::: ").Append(string.Join(" ", args));
        foreach (var (key, value) in theme.Variables)
        {
            builder.Append('\n').Append(key).Append(" = ").Append(value);
        }

        builder.Append("\n::: end theme");
    }

    // ─────────────────────────────── 行内 ───────────────────────────────

    /// <summary>按序输出一组行内节点。字面文本按最小转义，保证回读后字符身份不变。</summary>
    public static void AppendInlines(StringBuilder builder, IReadOnlyList<PrtInline> inlines)
    {
        if (inlines is null)
        {
            return;
        }

        foreach (var inline in inlines)
        {
            AppendInline(builder, inline);
        }
    }

    /// <summary>
    /// 行内源码序列化里的"简单情形"：文字 / 字面量 / 日期字面量 / 行内代码 / 强调 /
    /// 删除线 / 高亮 / 下划线 / 上下标 / 图片与链接 / 脚注。命中即写完返回 true。
    /// </summary>
    private static bool TryAppendSimpleInline(StringBuilder builder, PrtInline inline)
    {
        switch (inline)
        {
            case TextInline text:
                builder.Append(InlineEscape.Escape(text.Text, EscapeMode.Minimal));
                return true;
            case LiteralInline literal:
                builder.Append(literal.Text);
                return true;
            case DateLiteralInline date:
                builder.Append(date.Text);
                return true;
            case CodeInline code:
                AppendCodeSpan(builder, code.Text);
                return true;
            case EmphasisInline emphasis:
                AppendEmphasis(builder, emphasis);
                return true;
            case StrikeInline strike:
                AppendWrapped(builder, "~~", strike.Children);
                return true;
            case HighlightInline highlight:
                AppendWrapped(builder, "==", highlight.Children);
                return true;
            case UnderlineInline underline:
                AppendWrapped(builder, "+", underline.Children);
                return true;
            case SuperscriptInline superscript:
                AppendWrapped(builder, "^", superscript.Children);
                return true;
            case SubscriptInline subscript:
                AppendWrapped(builder, "~", subscript.Children);
                return true;
            case LinkInline { IsImage: true } image:
                builder.Append("![").Append(image.Alt).Append("](").Append(image.Url).Append(')');
                return true;
            case LinkInline link:
                builder.Append('[');
                AppendInlines(builder, link.Children);
                builder.Append("](").Append(link.Url).Append(')');
                return true;
            case FootnoteInline footnote:
                builder.Append("^[").Append(footnote.Content).Append(']');
                return true;
            default:
                return false;
        }
    }

    private static void AppendInline(StringBuilder builder, PrtInline inline)
    {
        if (TryAppendSimpleInline(builder, inline))
        {
            return;
        }

        switch (inline)
        {
            case KbdInline kbd:
                builder.Append("[[kbd:").Append(kbd.Keys).Append("]]");
                break;
            case ContentsInline contents:
                AppendContents(builder, contents);
                break;
            case RefInline refInline:
                builder.Append("[[ref:").Append(refInline.TargetId);
                if (!string.IsNullOrEmpty(refInline.DisplayText))
                {
                    builder.Append('|').Append(refInline.DisplayText);
                }

                builder.Append("]]");
                break;
            case TermLinkInline term:
                builder.Append('{').Append(term.Key);
                if (!string.IsNullOrEmpty(term.DisplayText))
                {
                    builder.Append('|').Append(term.DisplayText);
                }

                builder.Append('}');
                break;
            case ColorInline color:
                AppendColor(builder, color);
                break;
            case BackgroundColorInline background:
                AppendNamedWrap(builder, "bg", ColorName(background.Color), background.Children);
                break;
            case SizeInline size:
                AppendNamedWrap(builder, "size", SizeName(size.Size), size.Children);
                break;
            case InterpolationInline interpolation:
                builder.Append(interpolation.LiteralText);
                break;
            case LineBreakInline:
                builder.Append('\n');
                break;
            default:
                if (inline.RawText is { Length: > 0 } raw)
                {
                    builder.Append(raw);
                }

                break;
        }
    }

    private static void AppendEmphasis(StringBuilder builder, EmphasisInline emphasis)
    {
        if (emphasis.Bold && emphasis.Italic)
        {
            AppendWrapped(builder, "***", emphasis.Children);
        }
        else if (emphasis.Bold)
        {
            AppendWrapped(builder, "**", emphasis.Children);
        }
        else
        {
            AppendWrapped(builder, "*", emphasis.Children);
        }
    }

    private static void AppendCodeSpan(StringBuilder builder, string code)
    {
        // 内容含反引号时改用两连反引号包裹，避免与内容冲突。
        var fence = code.Contains('`', StringComparison.Ordinal) ? "``" : "`";
        builder.Append(fence).Append(code).Append(fence);
    }

    private static void AppendWrapped(StringBuilder builder, string marker, IReadOnlyList<PrtInline> children)
    {
        builder.Append(marker);
        AppendInlines(builder, children);
        builder.Append(marker);
    }

    private static void AppendColor(StringBuilder builder, ColorInline color)
    {
        builder.Append("[[color:").Append(ColorName(color.Color)).Append("]]");
        AppendInlines(builder, color.Children);
        builder.Append("[[/color]]");
    }

    private static void AppendNamedWrap(StringBuilder builder, string name, string value, IReadOnlyList<PrtInline> children)
    {
        builder.Append("[[").Append(name).Append(':').Append(value).Append("]]");
        AppendInlines(builder, children);
        builder.Append("[[/").Append(name).Append("]]");
    }

    private static void AppendContents(StringBuilder builder, ContentsInline contents)
    {
        builder.Append("[[contents");
        if (contents.Depth is { } depth)
        {
            builder.Append(':').Append(depth);
        }

        if (contents.Mode is { Length: > 0 } mode && mode != "all")
        {
            builder.Append(':').Append(mode);
        }

        builder.Append("]]");
    }

    // ─────────────────────────────── 枚举名映射 ───────────────────────────────

    private static string ColorName(NamedColor color) => color switch
    {
        NamedColor.Black => "black", NamedColor.White => "white", NamedColor.Gray => "gray",
        NamedColor.Navy => "navy", NamedColor.Red => "red", NamedColor.Orange => "orange",
        NamedColor.Yellow => "yellow", NamedColor.Green => "green", NamedColor.Teal => "teal",
        NamedColor.Blue => "blue", NamedColor.Purple => "purple", NamedColor.Cyan => "cyan",
        NamedColor.Magenta => "magenta", NamedColor.Brown => "brown", NamedColor.Olive => "olive",
        NamedColor.Maroon => "maroon", NamedColor.Danger => "danger", NamedColor.Warning => "warning",
        NamedColor.Info => "info", NamedColor.Success => "success",
        _ => "gray",
    };

    private static string SizeName(FontSizeScale size) => size switch
    {
        FontSizeScale.Small => "small", FontSizeScale.Normal => "normal",
        FontSizeScale.Large => "large", FontSizeScale.XLarge => "xlarge",
        _ => "normal",
    };

    private static string AlignmentName(TextAlignment alignment) => alignment switch
    {
        TextAlignment.Left => "left", TextAlignment.Center => "center",
        TextAlignment.Right => "right", TextAlignment.Justify => "justify",
        _ => "left",
    };

    private static string NumberingName(NumberingStyle style) => style switch
    {
        NumberingStyle.Mixed => "mixed", NumberingStyle.Cn => "cn",
        NumberingStyle.Arabic => "arabic", NumberingStyle.Roman => "roman",
        NumberingStyle.None => "none", _ => "mixed",
    };

    private static string CellAlignmentName(TableAlignment alignment) => alignment switch
    {
        TableAlignment.Left => "left", TableAlignment.Center => "center",
        TableAlignment.Right => "right", _ => "center",
    };

    private static string SemanticName(SemanticKind kind) => kind switch
    {
        SemanticKind.Note => "note", SemanticKind.Warning => "warning", SemanticKind.Danger => "danger",
        SemanticKind.Attention => "attention", SemanticKind.Example => "example",
        SemanticKind.Definition => "definition", SemanticKind.Quote => "quote",
        SemanticKind.Comment => "comment", SemanticKind.Info => "info", SemanticKind.Tip => "tip",
        SemanticKind.Result => "result", SemanticKind.Task => "task", _ => "note",
    };
}
