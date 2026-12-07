using Prt.Core.Diagnostics;
using Prt.Core.Parsing;
using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>
/// 行内节点源码区间的公开枚举入口（§5.1 映射层第 8 条）。
/// <para>
/// 记录类型 <see cref="InlineSpanItem"/> 与 <see cref="InlineSpan"/> 各自独立成文件
/// （一文件一职责，见《质量检查表》D-06）。
/// </para>
/// <para>
/// <see cref="InlineParser"/> 是程序集内部类型，界面与自检不能直接调用它；
/// 此出口与 <see cref="EditInlineProjector.ProjectFromMarkup"/> 同一模式——
/// 供契约用例断言「令牌区间切片 == 解析出的令牌原文」。
/// </para>
/// </summary>
public static class InlineSourceSpans
{
    /// <summary>解析行内文本，枚举所有携带源码区间的节点（普通文字节点除外，深度优先）。</summary>
    public static List<InlineSpanItem> Enumerate(string markup)
    {
        ArgumentNullException.ThrowIfNull(markup);

        var parsed = InlineParser.Parse(markup, 1, 1, new PrtOptions(), new DiagnosticBag());
        var items = new List<InlineSpanItem>();
        Append(items, parsed);
        return items;
    }

    private static void Append(List<InlineSpanItem> target, IEnumerable<PrtInline> inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline.SourceSpan is { } span)
            {
                target.Add(new InlineSpanItem(inline.GetType().Name, span, inline.Line, inline.Column));
            }

            AppendChildren(target, inline);
        }
    }

    private static void AppendChildren(List<InlineSpanItem> target, PrtInline inline)
    {
        switch (inline)
        {
            case EmphasisInline emphasis:
                Append(target, emphasis.Children);
                break;
            case StrikeInline strike:
                Append(target, strike.Children);
                break;
            case HighlightInline highlight:
                Append(target, highlight.Children);
                break;
            case UnderlineInline underline:
                Append(target, underline.Children);
                break;
            case SuperscriptInline superscript:
                Append(target, superscript.Children);
                break;
            case SubscriptInline subscript:
                Append(target, subscript.Children);
                break;
            case ColorInline color:
                Append(target, color.Children);
                break;
            case BackgroundColorInline background:
                Append(target, background.Children);
                break;
            case SizeInline size:
                Append(target, size.Children);
                break;
            case LinkInline { IsImage: false } link:
                Append(target, link.Children);
                break;
        }
    }
}
