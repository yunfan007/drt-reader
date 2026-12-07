using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Prt.Core;
using Prt.Core.Editing;
using Prt.Core.Rendering;

namespace Prt.App.Rendering.EditSurface;

/// <summary>
/// 把中性编辑模型 <see cref="EditInline"/> 构建为 <see cref="FlowDocument"/>。
/// <para>
/// 这是「所见即所得」的落点：排版取值全部来自 <see cref="PreviewStyle"/>（与
/// <see cref="VirtualPreviewBuilder"/> 同源），因此编辑面里的字体、字号、颜色、
/// 行高与最终预览一致——用户编辑时看到的就是提交后的样子。
/// </para>
/// </summary>
internal static class EditSurfaceBuilder
{
    /// <summary>构建一份可供 <c>RichTextBox</c> 承载的流文档。</summary>
    public static FlowDocument Build(
        IReadOnlyList<EditInline> runs,
        PreviewStyle style,
        EditSurfaceBaseline baseline,
        double paragraphBottomMargin)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(baseline);

        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            Background = Brushes.Transparent,
            // 字重与字形也必须显式落成基线值：否则会从 RichTextBox 继承，
            // 回读时就无法用「是否偏离基线」来判定加粗/斜体。
            FontFamily = baseline.Family,
            FontSize = baseline.FontSize,
            FontWeight = baseline.Weight,
            FontStyle = baseline.FontStyle,
            Foreground = baseline.Foreground,
        };

        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, paragraphBottomMargin),
            LineHeight = baseline.FontSize * 1.65d,
        };
        document.Blocks.Add(paragraph);

        foreach (var run in runs)
        {
            AppendInline(paragraph.Inlines, run, style, baseline);
        }

        return document;
    }

    private static void AppendInline(
        InlineCollection target,
        EditInline run,
        PreviewStyle style,
        EditSurfaceBaseline baseline)
    {
        switch (run.Kind)
        {
            case EditInlineKind.Token:
                target.Add(BuildTokenInline(run, style, baseline));
                break;

            case EditInlineKind.Link:
                target.Add(BuildLink(run, style));
                break;

            default:
                if (string.Equals(run.Text, "\n", StringComparison.Ordinal))
                {
                    target.Add(new LineBreak());
                }
                else if (run.Text.Length > 0)
                {
                    target.Add(BuildTextRun(run, style, baseline));
                }

                break;
        }
    }

    /// <summary>普通文字（可带行内格式）。</summary>
    private static Run BuildTextRun(EditInline run, PreviewStyle style, EditSurfaceBaseline baseline)
    {
        var format = run.Format;
        var isCode = format.HasFlag(InlineFormat.Code);

        return new Run(run.Text)
        {
            FontFamily = isCode ? style.MonoFamily : baseline.Family,
            FontSize = ResolveFontSize(run, baseline, isCode),
            FontWeight = format.HasFlag(InlineFormat.Bold) ? FontWeights.Bold : baseline.Weight,
            FontStyle = format.HasFlag(InlineFormat.Italic) ? FontStyles.Italic : baseline.FontStyle,
            Foreground = ResolveForeground(run, style, baseline, isCode),
            Background = ResolveBackground(run, style, baseline, isCode),
            BaselineAlignment = ResolveBaseline(format),
            TextDecorations = BuildDecorations(format),
        };
    }

    private static double ResolveFontSize(EditInline run, EditSurfaceBaseline baseline, bool isCode)
    {
        if (isCode)
        {
            return Math.Max(1d, baseline.FontSize - 1.5d);
        }

        return run.Size is { } size ? ColorPalette.FontSizePixel(size) : baseline.FontSize;
    }

    private static Brush ResolveForeground(
        EditInline run,
        PreviewStyle style,
        EditSurfaceBaseline baseline,
        bool isCode)
    {
        if (isCode)
        {
            return style.CodeText;
        }

        return run.Foreground is { } named ? PreviewStyle.NamedBrush(named) : baseline.Foreground;
    }

    private static Brush ResolveBackground(
        EditInline run,
        PreviewStyle style,
        EditSurfaceBaseline baseline,
        bool isCode)
    {
        if (run.Format.HasFlag(InlineFormat.Highlight))
        {
            return style.HighlightBackground;
        }

        if (isCode)
        {
            return style.CodeBackground;
        }

        return run.Background is { } named ? PreviewStyle.NamedBrush(named) : baseline.Background;
    }

    private static BaselineAlignment ResolveBaseline(InlineFormat format)
    {
        if (format.HasFlag(InlineFormat.Superscript))
        {
            return BaselineAlignment.Superscript;
        }

        return format.HasFlag(InlineFormat.Subscript) ? BaselineAlignment.Subscript : BaselineAlignment.Baseline;
    }

    /// <summary>删除线与下划线；两者同时存在时合并为一个装饰集合。</summary>
    private static TextDecorationCollection? BuildDecorations(InlineFormat format)
    {
        var strike = format.HasFlag(InlineFormat.Strike);
        var underline = format.HasFlag(InlineFormat.Underline);
        if (!strike && !underline)
        {
            return null;
        }

        if (strike && !underline)
        {
            return TextDecorations.Strikethrough;
        }

        if (!strike)
        {
            return TextDecorations.Underline;
        }

        var combined = new TextDecorationCollection();
        foreach (var decoration in TextDecorations.Strikethrough)
        {
            combined.Add(decoration.Clone());
        }

        foreach (var decoration in TextDecorations.Underline)
        {
            combined.Add(decoration.Clone());
        }

        combined.Freeze();
        return combined;
    }

    private static Hyperlink BuildLink(EditInline run, PreviewStyle style)
        => new(new Run(run.Text))
        {
            Foreground = style.Link,
            TextDecorations = null,
            // 编辑面里不设置 NavigateUri：否则点击链接会真的打开外部浏览器。
            // 目标地址放在 Tag 上，回读时取回，提交后写进源码。
            Tag = run,
        };

    /// <summary>
    /// 原子令牌：以 <see cref="InlineUIContainer"/> 承载一个只读元素，
    /// 编辑面里不可局部编辑，但可整体选中、删除或剪切（删除即删去该标记）。
    /// <para>
    /// <c>internal</c>：令牌 chip 化（P1）之后，改完载荷要**就地**换掉这一个 chip 的外观，
    /// 由视图层复用本方法重建，不必重排整份流文档（那会丢掉光标与选择）。
    /// </para>
    /// </summary>
    internal static InlineUIContainer BuildTokenInline(EditInline run, PreviewStyle style, EditSurfaceBaseline baseline)
    {
        var token = run.Token!;
        var text = new TextBlock
        {
            Text = token.DisplayText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var border = new Border
        {
            Padding = new Thickness(3, 0, 3, 0),
            CornerRadius = new CornerRadius(3),
            Child = text,
        };
        var container = new InlineUIContainer { Child = border, BaselineAlignment = BaselineAlignment.Center };

        switch (token.Kind)
        {
            case EditTokenKind.Kbd:
                text.FontFamily = style.MonoFamily;
                text.FontSize = Math.Max(1d, baseline.FontSize - 2d);
                text.Foreground = style.KbdText;
                border.Background = style.KbdBackground;
                border.BorderBrush = style.KbdBorder;
                border.BorderThickness = new Thickness(1);
                break;

            case EditTokenKind.Footnote:
                text.FontSize = Math.Max(1d, baseline.FontSize - 3d);
                text.Foreground = style.Accent;
                container.BaselineAlignment = BaselineAlignment.Superscript;
                break;

            case EditTokenKind.Reference:
            case EditTokenKind.TermLink:
                text.Foreground = style.Link;
                break;

            case EditTokenKind.Contents:
                text.Foreground = style.SubtleText;
                break;

            case EditTokenKind.Image:
                text.Foreground = style.MutedText;
                border.Background = style.Surface;
                break;

            default:
                // 插值降级与日期字面量：等宽 + 次要文字色（与预览的降级呈现一致）。
                text.FontFamily = style.MonoFamily;
                text.Foreground = style.MutedText;
                break;
        }

        container.Tag = run;
        return container;
    }
}
