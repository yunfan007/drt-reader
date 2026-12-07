using System.Globalization;
using Prt.Core.Diagnostics;
using Prt.Core.Parsing;
using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>
/// 把解析得到的 <see cref="PrtInline"/> 树投影为中性编辑模型 <see cref="EditInline"/>。
/// <para>
/// 投影是「渲染前」的一步：编辑面据中性模型构建富文本，提交时再由中性模型写回 PRT 标记。
/// 由于投影把嵌套格式**压平到字符级**（如 `[[color:red]]**a**[[/color]]**b**` 的两段
/// 分别携带各自的格式），写回时的嵌套顺序由 <see cref="InlineMarkupWriter"/> 统一决定——
/// 语义等价，但与原源码的书写顺序不一定逐字相同。
/// </para>
/// <para>
/// 无法由可见文字反推源码形态的行内节点（交叉引用、脚注、目录、插图、插值降级等）
/// 一律投影为 <see cref="EditInlineKind.Token"/>，其 <see cref="EditToken.Markup"/>
/// 在此处依节点数据重建，写回时逐字输出。
/// </para>
/// </summary>
public static class EditInlineProjector
{
    /// <summary>投影格式上下文（沿树递归累积）。</summary>
    private readonly record struct FormatContext(
        InlineFormat Format,
        NamedColor? Foreground,
        NamedColor? Background,
        FontSizeScale? Size);

    /// <summary>把一个块的行内序列投影为中性编辑模型。</summary>
    public static List<EditInline> Project(IEnumerable<PrtInline> inlines)
    {
        ArgumentNullException.ThrowIfNull(inlines);

        var result = new List<EditInline>();
        Append(result, inlines, default);
        return result;
    }

    /// <summary>
    /// 解析一段 PRT 行内标记文本并投影为中性模型。
    /// <para>
    /// 主要供写回校验与回归测试使用：<c>InlineParser</c> 是程序集内部类型，
    /// 界面层不能直接调用它解析行内文本，故在此提供公开入口。
    /// </para>
    /// </summary>
    public static List<EditInline> ProjectFromMarkup(string markup)
    {
        ArgumentNullException.ThrowIfNull(markup);

        var parsed = InlineParser.Parse(markup, 1, 1, new PrtOptions(), new DiagnosticBag());
        return Project(parsed);
    }

    private static void Append(List<EditInline> target, IEnumerable<PrtInline> inlines, FormatContext context)
    {
        foreach (var inline in inlines)
        {
            Append(target, inline, context);
        }
    }

    /// <summary>
    /// 纯格式包裹：强调 / 删除线 / 高亮 / 下划线 / 上下标（叠加 Format 标志），
    /// 前景色 / 背景色 / 字号（替换对应上下文项）。内容照常递归投影。
    /// </summary>
    private static bool TryAppendFormatted(List<EditInline> target, PrtInline inline, FormatContext context)
    {
        switch (inline)
        {
            case EmphasisInline emphasis:
                Append(target, emphasis.Children, context with
                {
                    Format = context.Format
                        | (emphasis.Bold ? InlineFormat.Bold : InlineFormat.None)
                        | (emphasis.Italic ? InlineFormat.Italic : InlineFormat.None),
                });
                return true;

            case StrikeInline strike:
                Append(target, strike.Children, context with { Format = context.Format | InlineFormat.Strike });
                return true;

            case HighlightInline highlight:
                Append(target, highlight.Children, context with { Format = context.Format | InlineFormat.Highlight });
                return true;

            case UnderlineInline underline:
                Append(target, underline.Children, context with { Format = context.Format | InlineFormat.Underline });
                return true;

            case SuperscriptInline superscript:
                Append(target, superscript.Children, context with { Format = context.Format | InlineFormat.Superscript });
                return true;

            case SubscriptInline subscript:
                Append(target, subscript.Children, context with { Format = context.Format | InlineFormat.Subscript });
                return true;

            case ColorInline color:
                Append(target, color.Children, context with { Foreground = color.Color });
                return true;

            case BackgroundColorInline background:
                Append(target, background.Children, context with { Background = background.Color });
                return true;

            case SizeInline size:
                Append(target, size.Children, context with { Size = size.Size });
                return true;

            default:
                return false;
        }
    }

    private static void Append(List<EditInline> target, PrtInline inline, FormatContext context)
    {
        if (TryAppendFormatted(target, inline, context))
        {
            return;
        }

        switch (inline)
        {
            case TextInline text:
                AppendText(target, text.Text, context);
                break;

            case LiteralInline literal:
                AppendText(target, literal.Text, context);
                break;

            case CodeInline code:
                // 行内代码的内容不解析任何标记，故只保留 Code 标志，不再叠加其它格式。
                AppendText(target, code.Text, context with { Format = InlineFormat.Code });
                break;

            case LinkInline { IsImage: false } link:
                // 链接内部若含格式，压平为纯文本：编辑面里的链接文字按单一格式呈现。
                target.Add(EditInline.NewLink(InlineParser.ToPlainText(link.Children), link.Url));
                break;

            case LineBreakInline:
                target.Add(EditInline.NewLineBreak());
                break;

            default:
                if (!TryAppendToken(target, inline))
                {
                    AppendText(target, inline.RawText ?? string.Empty, context);
                }

                break;
        }
    }

    /// <summary>
    /// 投影成**原子令牌**的行内：图片 / 交叉引用 / 术语链接 / 脚注 / 键盘按键 / 目录 /
    /// 插值（COMP 降级为原文）/ 日期字面量。命中即写完整理返回 true。
    /// </summary>
    private static bool TryAppendToken(List<EditInline> target, PrtInline inline)
    {
        switch (inline)
        {
            case LinkInline image:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Image,
                    "![" + image.Alt + "](" + image.Url + ")",
                    string.IsNullOrWhiteSpace(image.Alt) ? "[图片]" : "[图片: " + image.Alt + "]")));
                return true;

            case RefInline reference:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Reference,
                    "[[ref:" + reference.TargetId
                    + (reference.DisplayText is null ? string.Empty : "|" + reference.DisplayText) + "]]",
                    reference.ResolvedText ?? reference.DisplayText ?? reference.TargetId)));
                return true;

            case TermLinkInline term:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.TermLink,
                    "{" + term.Key + (term.DisplayText is null ? string.Empty : "|" + term.DisplayText) + "}",
                    term.ResolvedText ?? term.DisplayText ?? term.Key)));
                return true;

            case FootnoteInline footnote:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Footnote,
                    "^[" + footnote.Content + "]",
                    "[" + footnote.Number.ToString(CultureInfo.InvariantCulture) + "]")));
                return true;

            case KbdInline kbd:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Kbd,
                    "[[kbd:" + kbd.Keys + "]]",
                    kbd.Keys)));
                return true;

            case MathInline math:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Math,
                    "[[math:" + math.Source + "]]",
                    math.Source)));
                return true;

            case ContentsInline contents:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Contents,
                    BuildContentsMarkup(contents),
                    "目录")));
                return true;

            case InterpolationInline interpolation:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.Interpolation,
                    interpolation.LiteralText,
                    interpolation.LiteralText)));
                return true;

            case DateLiteralInline date:
                target.Add(EditInline.NewToken(new EditToken(
                    EditTokenKind.DateLiteral,
                    date.Text,
                    date.Text)));
                return true;

            default:
                return false;
        }
    }

    /// <summary>重建 `[[contents]]` 的源码形态（含 depth / mode 参数）。</summary>
    private static string BuildContentsMarkup(ContentsInline contents)
    {
        if (contents.Depth is null && !string.Equals(contents.Mode, "numbered", StringComparison.OrdinalIgnoreCase))
        {
            return "[[contents]]";
        }

        var builder = new System.Text.StringBuilder("[[contents");
        if (contents.Depth is { } depth)
        {
            builder.Append(" depth=").Append(depth.ToString(CultureInfo.InvariantCulture));
        }

        if (string.Equals(contents.Mode, "numbered", StringComparison.OrdinalIgnoreCase))
        {
            builder.Append(" mode=numbered");
        }

        return builder.Append("]]").ToString();
    }

    /// <summary>追加一段文字；与上一段格式相同则就地合并（避免写回时出现相邻的重复标记）。</summary>
    private static void AppendText(List<EditInline> target, string text, FormatContext context)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (target.Count > 0
            && target[^1] is { Kind: EditInlineKind.Text } previous
            && previous.Format == context.Format
            && previous.Foreground == context.Foreground
            && previous.Background == context.Background
            && previous.Size == context.Size
            && !string.Equals(previous.Text, "\n", StringComparison.Ordinal)
            && text != "\n")
        {
            target[^1] = EditInline.NewText(
                previous.Text + text,
                context.Format,
                context.Foreground,
                context.Background,
                context.Size);
            return;
        }

        target.Add(EditInline.NewText(text, context.Format, context.Foreground, context.Background, context.Size));
    }
}
