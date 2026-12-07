using System.Windows;
using System.Windows.Documents;
using Prt.Core;
using Prt.Core.Editing;

namespace Prt.App.Rendering.EditSurface;

/// <summary>
/// 把编辑面（<see cref="FlowDocument"/>）回读为中性编辑模型 <see cref="EditInline"/>。
/// <para>
/// 格式判定采用「与基线比较」：只有**偏离基线**的属性才算行内格式。
/// 这样标题块（基线本身就是半粗、大字）不会被误写成 `**…**`，而用户在标题里
/// 额外加粗、改字号等操作仍能正确识别为行内标记。
/// </para>
/// <para>
/// 段落之间的分隔记为换行；<see cref="InlineUIContainer"/> 按 <c>Tag</c> 还原为原子令牌。
/// </para>
/// </summary>
internal static class EditSurfaceReader
{
    /// <summary>读回编辑面内容。</summary>
    public static List<EditInline> Read(FlowDocument document, PreviewStyle style, EditSurfaceBaseline baseline)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(baseline);

        var result = new List<EditInline>();
        var index = 0;
        foreach (var block in document.Blocks)
        {
            if (index > 0)
            {
                result.Add(EditInline.NewLineBreak());
            }

            index++;

            if (block is Paragraph paragraph)
            {
                AppendInlines(result, paragraph.Inlines, style, baseline);
            }
            else
            {
                // 非段落块（粘贴产生的列表 / 表格等）：按纯文本保留内容，不丢，但结构不还原。
                AppendPlainText(result, new TextRange(block.ContentStart, block.ContentEnd).Text);
            }
        }

        TrimTrailingLineBreaks(result);
        return result;
    }

    private static void AppendInlines(
        List<EditInline> target,
        IEnumerable<Inline> inlines,
        PreviewStyle style,
        EditSurfaceBaseline baseline)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case LineBreak:
                    target.Add(EditInline.NewLineBreak());
                    break;

                case Run run:
                    AppendRun(target, run, style, baseline);
                    break;

                // Span 必须在 Hyperlink 之后：Hyperlink 派生自 Span。
                case Hyperlink hyperlink:
                    AppendHyperlink(target, hyperlink);
                    break;

                case Span span:
                    AppendInlines(target, span.Inlines, style, baseline);
                    break;

                case InlineUIContainer { Tag: EditInline { Kind: EditInlineKind.Token } token }:
                    target.Add(token);
                    break;

                case InlineUIContainer container:
                    // 非令牌的内嵌元素（仅在粘贴等异常路径出现）：按纯文本保留，内容不丢。
                    AppendPlainText(target, new TextRange(container.ContentStart, container.ContentEnd).Text);
                    break;

                default:
                    AppendPlainText(target, new TextRange(inline.ContentStart, inline.ContentEnd).Text);
                    break;
            }
        }
    }

    private static void AppendRun(
        List<EditInline> target,
        Run run,
        PreviewStyle style,
        EditSurfaceBaseline baseline)
    {
        if (run.Text.Length == 0)
        {
            return;
        }

        var detected = DetectFormat(run, style, baseline);
        target.Add(EditInline.NewText(run.Text, detected.Format, detected.Foreground, detected.Background, detected.Size));
    }

    private static void AppendHyperlink(List<EditInline> target, Hyperlink hyperlink)
    {
        var text = new TextRange(hyperlink.ContentStart, hyperlink.ContentEnd).Text;
        var url = hyperlink.Tag as string ?? hyperlink.NavigateUri?.OriginalString ?? string.Empty;
        if (text.Length == 0 && url.Length == 0)
        {
            return;
        }

        target.Add(EditInline.NewLink(text, url));
    }

    private static void AppendPlainText(List<EditInline> target, string text)
    {
        var trimmed = text.TrimEnd('\r', '\n');
        if (trimmed.Length > 0)
        {
            target.Add(EditInline.NewText(trimmed));
        }
    }

    /// <summary>去掉末尾多余的换行（段落分隔在序列化尾部会不断累积）。</summary>
    private static void TrimTrailingLineBreaks(List<EditInline> runs)
    {
        while (runs.Count > 0
               && runs[^1] is { Kind: EditInlineKind.Text } last
               && string.Equals(last.Text, "\n", StringComparison.Ordinal))
        {
            runs.RemoveAt(runs.Count - 1);
        }
    }

    /// <summary>由编辑面的实际属性反推行内格式。</summary>
    private static DetectedFormat DetectFormat(Run run, PreviewStyle style, EditSurfaceBaseline baseline)
    {
        var isCode = EditSurfaceProbe.SameFamily(run.FontFamily, style.MonoFamily);
        var format = InlineFormat.None;

        if (isCode)
        {
            // 行内代码的内容不解析任何标记，其余格式一律不叠加。
            format |= InlineFormat.Code;
            return new DetectedFormat(format, null, null, null);
        }

        if (run.FontWeight != baseline.Weight)
        {
            format |= InlineFormat.Bold;
        }

        if (run.FontStyle != baseline.FontStyle)
        {
            format |= InlineFormat.Italic;
        }

        if (run.BaselineAlignment == BaselineAlignment.Superscript)
        {
            format |= InlineFormat.Superscript;
        }
        else if (run.BaselineAlignment == BaselineAlignment.Subscript)
        {
            format |= InlineFormat.Subscript;
        }

        if (HasDecoration(run, TextDecorationLocation.Strikethrough))
        {
            format |= InlineFormat.Strike;
        }

        if (HasDecoration(run, TextDecorationLocation.Underline))
        {
            format |= InlineFormat.Underline;
        }

        NamedColor? background = null;
        if (!EditSurfaceProbe.SameBrush(run.Background, baseline.Background))
        {
            // 高亮（`==…==`）与背景色（`[[bg:…]]`）在 PRT 里是不同标记，此处先行区分。
            if (EditSurfaceProbe.SameBrush(run.Background, style.HighlightBackground))
            {
                format |= InlineFormat.Highlight;
            }
            else if (EditSurfaceProbe.TryMatchNamedColor(run.Background, out var namedBackground))
            {
                background = namedBackground;
            }
        }

        NamedColor? foreground = null;
        if (!EditSurfaceProbe.SameBrush(run.Foreground, baseline.Foreground)
            && EditSurfaceProbe.TryMatchNamedColor(run.Foreground, out var namedForeground))
        {
            foreground = namedForeground;
        }

        FontSizeScale? size = null;
        if (Math.Abs(run.FontSize - baseline.FontSize) > 0.01d
            && EditSurfaceProbe.TryMatchFontScale(run.FontSize, out var scale))
        {
            size = scale;
        }

        return new DetectedFormat(format, foreground, background, size);
    }

    private static bool HasDecoration(Run run, TextDecorationLocation location)
    {
        if (run.TextDecorations is not { Count: > 0 } decorations)
        {
            return false;
        }

        foreach (var decoration in decorations)
        {
            if (decoration.Location == location)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>一次格式探测的结果（避免多返回值元组在调用处散开）。</summary>
    private readonly record struct DetectedFormat(
        InlineFormat Format,
        NamedColor? Foreground,
        NamedColor? Background,
        FontSizeScale? Size);
}
