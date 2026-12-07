using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

// 行内（PreviewBuilder 的 partial；拆分依据见《工程改进方案》§4.8 / D-06）。
internal sealed partial class PreviewBuilder
{
    // ─────────────────────────────── 行内 ───────────────────────────────

    // internal：VirtualPreviewBuilder（虚拟预览的逐块渲染器）复用同一套行内渲染规则，
    // 保证「打印/导出的 FlowDocument」与「虚拟预览的块 FE」在行内格式上单一实现（D-06 单一职责）。
    internal void AppendInlines(InlineCollection target, IEnumerable<PrtInline> inlines)
    {
        foreach (var inline in inlines)
        {
            AppendInline(target, inline);
        }
    }

    /// <summary>是否为"平面"行内（文字 / 字面量 / 行内代码 / 强调）。</summary>
    private static bool IsPlainInline(PrtInline inline)
        => inline is TextInline or LiteralInline or CodeInline or MathInline or EmphasisInline;

    /// <summary>文字 / 字面量 / 行内代码 / 强调：直接产出一个 Run 或 Span 的"平面"行内。</summary>
    private void TryAppendPlainInlineCore(InlineCollection target, PrtInline inline)
    {
        switch (inline)
        {
            case TextInline text:
                target.Add(new Run(text.Text));
                break;

            case LiteralInline literal:
                target.Add(new Run(literal.Text));
                break;

            case CodeInline code:
                target.Add(new Run(code.Text)
                {
                    FontFamily = _style.MonoFamily,
                    FontSize = _style.BodyFontSize - 1.5,
                    Background = _style.CodeBackground,
                    Foreground = _style.CodeText,
                });
                break;

            case MathInline math:
                target.Add(MathFormatter.Build(
                    math.Source,
                    _style.BodyFontSize,
                    _style.Text,
                    new FontFamily("Cambria Math, Segoe UI Symbol, " + _style.MonoFamily.Source)));
                break;

            case EmphasisInline emphasis:
            {
                var span = new Span();
                if (emphasis.Bold)
                {
                    span.FontWeight = FontWeights.Bold;
                }

                if (emphasis.Italic)
                {
                    span.FontStyle = FontStyles.Italic;
                }

                AppendInlines(span.Inlines, emphasis.Children);
                target.Add(span);
                break;
            }
        }
    }

    /// <summary>
    /// 纯装饰型行内：删除线 / 高亮 / 下划线 / 上下标（换 Span 的排版属性）、
    /// 前景色 / 背景色 / 字号（换 Span 的画笔与字号）。命中即写完返回 true。
    /// </summary>
    private bool TryAppendSpanWrapped(InlineCollection target, PrtInline inline)
    {
        switch (inline)
        {
            case StrikeInline strike:
            {
                var span = new Span { TextDecorations = TextDecorations.Strikethrough };
                AppendInlines(span.Inlines, strike.Children);
                target.Add(span);
                return true;
            }

            case HighlightInline highlight:
            {
                var span = new Span { Background = _style.HighlightBackground };
                AppendInlines(span.Inlines, highlight.Children);
                target.Add(span);
                return true;
            }

            case UnderlineInline underline:
            {
                var span = new Span { TextDecorations = TextDecorations.Underline };
                AppendInlines(span.Inlines, underline.Children);
                target.Add(span);
                return true;
            }

            case SuperscriptInline superscript:
            {
                var span = new Span
                {
                    BaselineAlignment = BaselineAlignment.Superscript,
                    FontSize = _style.BodyFontSize - 3,
                };
                AppendInlines(span.Inlines, superscript.Children);
                target.Add(span);
                return true;
            }

            case SubscriptInline subscript:
            {
                var span = new Span
                {
                    BaselineAlignment = BaselineAlignment.Subscript,
                    FontSize = _style.BodyFontSize - 3,
                };
                AppendInlines(span.Inlines, subscript.Children);
                target.Add(span);
                return true;
            }

            case ColorInline color:
            {
                var span = new Span { Foreground = PreviewStyle.NamedBrush(color.Color) };
                AppendInlines(span.Inlines, color.Children);
                target.Add(span);
                return true;
            }

            case BackgroundColorInline background:
            {
                var span = new Span { Background = PreviewStyle.NamedBrush(background.Color) };
                AppendInlines(span.Inlines, background.Children);
                target.Add(span);
                return true;
            }

            case SizeInline size:
            {
                var span = new Span { FontSize = ColorPalette.FontSizePixel(size.Size) };
                AppendInlines(span.Inlines, size.Children);
                target.Add(span);
                return true;
            }

            default:
                return false;
        }
    }

    private void AppendInline(InlineCollection target, PrtInline inline)
    {
        if (IsPlainInline(inline))
        {
            TryAppendPlainInlineCore(target, inline);
            return;
        }

        if (TryAppendSpanWrapped(target, inline))
        {
            return;
        }

        switch (inline)
        {
            case KbdInline kbd:
                target.Add(new Run(kbd.Keys)
                {
                    FontFamily = _style.MonoFamily,
                    FontSize = _style.BodyFontSize - 2,
                    Background = _style.KbdBackground,
                    Foreground = _style.KbdText,
                });
                break;

            case FootnoteInline footnote:
                target.Add(new Run("[" + footnote.Number + "]")
                {
                    BaselineAlignment = BaselineAlignment.Superscript,
                    FontSize = _style.BodyFontSize - 3,
                    Foreground = _style.Accent,
                });
                break;

            case RefInline reference:
                AppendAnchorLink(target, reference.ResolvedText ?? reference.DisplayText ?? reference.TargetId, reference.ResolvedTarget, null);
                break;

            case TermLinkInline term:
                AppendAnchorLink(target, term.ResolvedText ?? term.DisplayText ?? term.Key, null, term.Definition);
                break;

            case LinkInline link:
                AppendLink(target, link);
                break;

            case ContentsInline contents:
                AppendContentsInline(target, contents);
                break;

            // 【计算】`{{ }}` 不是本标准的计算构造，按 5.3 / CT-04 作字面文本输出（不参与求值）。
            case InterpolationInline interpolation:
                target.Add(new Run(interpolation.LiteralText)
                {
                    FontFamily = _style.MonoFamily,
                    Foreground = _style.MutedText,
                    ToolTip = "双花括号不是本标准的计算构造（12 章首），按字面文本输出",
                });
                break;

            case DateLiteralInline date:
                target.Add(new Run(date.Text));
                break;

            // 【计算】端口就地显示（15.11.2）：未回填→降级原文，失败→红色错误文本，多值→保留换行。
            case OutputPortInline port:
                AppendPortValue(target, port);
                break;

            case LineBreakInline:
                target.Add(new LineBreak());
                break;

            default:
                target.Add(new Run(inline.RawText ?? string.Empty));
                break;
        }
    }

    /// <summary>运行失败文本的画笔（与 HTML 导出的 <c>.prt-output-error</c> 同色）。</summary>
    private static readonly Brush PortErrorBrush = CreatePortErrorBrush();

    private static Brush CreatePortErrorBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xB0, 0x00, 0x20));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// 端口就地显示的 WPF 形态（15.11.2）：未回填→降级原文；失败→红色；空→不产出任何 Run
    /// （空列表在标准里就是"空白"，硬塞一个空 Run 会白占一个内联位）。
    /// </summary>
    private void AppendPortValue(InlineCollection target, OutputPortInline port)
    {
        if (!port.Executed)
        {
            target.Add(new Run(port.RawText ?? "output:" + port.PortId)
            {
                FontFamily = _style.MonoFamily,
                Foreground = _style.MutedText,
                ToolTip = "计算未执行，已按标准 11.2 降级为原文",
            });
            return;
        }

        var value = port.Value ?? string.Empty;
        if (value.Length == 0)
        {
            return;
        }

        var isError = value.StartsWith("[错误]", StringComparison.Ordinal);
        target.Add(new Run(value)
        {
            Foreground = isError ? PortErrorBrush : _style.Text,
            ToolTip = isError ? "端口 " + port.PortId + " 的运行块执行失败" : null,
        });
    }

    private void AppendAnchorLink(InlineCollection target, string text, IReferenceable? referenceTarget, string? tooltip)
    {
        var hyperlink = new Hyperlink(new Run(text))
        {
            Foreground = _style.Link,
            ToolTip = tooltip,
        };

        if (referenceTarget is PrtBlock block)
        {
            hyperlink.Tag = block;
            hyperlink.Click += OnAnchorLinkClick;
        }
        target.Add(hyperlink);
    }

    private void AppendLink(InlineCollection target, LinkInline link)
    {
        if (link.IsImage)
        {
            AppendImageInline(target, link);
            return;
        }

        var hyperlink = new Hyperlink { Foreground = _style.Link };
        AppendInlines(hyperlink.Inlines, link.Children);
        if (Uri.TryCreate(link.Url, UriKind.Absolute, out var uri))
        {
            hyperlink.NavigateUri = uri;
        }
        else
        {
            hyperlink.ToolTip = link.Url;
        }
        target.Add(hyperlink);
    }

    private void AppendImageInline(InlineCollection target, LinkInline link)
    {
        var image = TryLoadImage(link.Url);
        if (image is not null)
        {
            target.Add(new InlineUIContainer(new Image
            {
                Source = image,
                Stretch = Stretch.Uniform,
                MaxHeight = 320,
            }));
            return;
        }

        target.Add(new Run("[图片: " + (string.IsNullOrWhiteSpace(link.Alt) ? link.Url : link.Alt) + "]")
        {
            Foreground = _style.MutedText,
            Background = _style.Surface,
            ToolTip = link.Url,
        });
    }

    private void AppendContentsInline(InlineCollection target, ContentsInline contents)
    {
        foreach (var entry in FilterToc(contents.Depth, contents.Mode))
        {
            target.Add(new LineBreak());
            target.Add(new Run(new string(' ', Math.Max(0, entry.Level - 1) * 3) + "· " + JoinNumber(entry.Number, entry.Title))
            {
                Foreground = _style.SubtleText,
            });
        }
    }

    private void AppendTocList(BlockCollection target, ContentsInline contents)
    {
        var entries = FilterToc(contents.Depth, contents.Mode);
        if (entries.Count == 0)
        {
            target.Add(new Paragraph(new Run("（目录：当前无已编号章节）"))
            {
                FontStyle = FontStyles.Italic,
                Foreground = _style.MutedText,
                Margin = new Thickness(0, 0, 0, 12),
            });
            return;
        }

        var list = new List
        {
            MarkerStyle = TextMarkerStyle.None,
            Margin = new Thickness(12, 0, 0, 14),
            Padding = new Thickness(0),
        };

        foreach (var entry in entries)
        {
            list.ListItems.Add(CreateTocListItem(entry));
        }

        target.Add(list);
    }

    private List<TocEntry> FilterToc(int? depth, string mode)
    {
        var result = new List<TocEntry>();
        if (Structure is null)
        {
            return result;
        }

        foreach (var entry in Structure.Toc)
        {
            if (depth.HasValue && entry.Level > depth.Value)
            {
                continue;
            }
            if (string.Equals(mode, "numbered", StringComparison.OrdinalIgnoreCase) && !entry.IsNumbered)
            {
                continue;
            }
            result.Add(entry);
        }

        return result;
    }

    private static string JoinNumber(string? number, string? title)
        => string.IsNullOrWhiteSpace(number) ? title ?? string.Empty : number + " " + title;
}
