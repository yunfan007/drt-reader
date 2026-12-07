using System.Globalization;
using System.Text;
using Prt.Core.Rendering;
using Prt.Core.Computation;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Runtime;

namespace Prt.Core.Export;

/// <summary>
/// HTML 导出渲染器（《PRT 标准》13：HTML 为唯一全程支持全部特性的目标）。
/// 样式全部来自主题（第 12 章 / 附录 C），不出现任何文档内联样式声明。
/// </summary>
public sealed partial class HtmlRenderer
{
    /// <summary>渲染为完整 HTML 文档。</summary>
    public static string Render(PrtDocument document)
    {
        var themeBlocks = PrtTreeThemeBlocks(document.Root);
        var theme = PrtTheme.Resolve(document.Metadata.Theme, themeBlocks, out var resolvedThemeName);

        var sb = new StringBuilder();
        var renderer = new HtmlRenderer(sb, document, theme);
        var style = FindDocumentStyle(document.Root);

        sb.Append("<!DOCTYPE html>\n<html lang=\"")
            .Append(Escape(document.Metadata.Language ?? "zh-CN"))
            .Append("\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>").Append(Escape(document.Metadata.Title ?? "PRT 文档")).Append("</title>\n")
            .Append("<meta name=\"generator\" content=\"PRT CORE renderer / spec ")
            .Append(Escape(PrtCapabilities.SpecificationVersion)).Append("\">\n")
            .Append("<meta name=\"prt-theme\" content=\"").Append(Escape(resolvedThemeName)).Append("\">\n")
            .Append("<style>\n").Append(BuildStyle(theme)).Append("</style>\n</head>\n<body")
            .Append(BuildBodyStyle(style))
            .Append(">\n")
            .Append(BuildWatermark(style, resolvedThemeName))
            .Append("<article class=\"prt-document prt-theme-").Append(Escape(resolvedThemeName)).Append("\">\n");

        renderer.WriteBlocks(document.Root.Children);
        renderer.WriteFootnoteArea(document);

        sb.Append("</article>\n</body>\n</html>\n");
        return sb.ToString();
    }

    private static IEnumerable<ThemeBlock> PrtTreeThemeBlocks(PrtBlock root)
    {
        foreach (var block in Structure.PrtTree.WalkBlocks(root))
        {
            if (block is ThemeBlock theme)
            {
                yield return theme;
            }
        }
    }

    /// <summary>文档级样式块（标准 8.5）：取顶层首个 `::: style`。</summary>
    private static DocumentStyleBlock? FindDocumentStyle(DocumentBlock root)
        => root.Children.OfType<DocumentStyleBlock>().FirstOrDefault();

    /// <summary>把 `::: style` 的默认值写成 `body` 的行内样式（标准 8.5）。</summary>
    private static string BuildBodyStyle(DocumentStyleBlock? style)
    {
        if (style is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        if (style.Align.HasValue)
        {
            sb.Append("text-align:").Append(AlignmentName(style.Align.Value)).Append(';');
        }

        if (style.FontChain.Count > 0)
        {
            sb.Append("font-family:").Append(BuildFontFamily(style.FontChain)).Append(';');
        }

        if (style.FontSize.HasValue)
        {
            sb.Append("font-size:").Append(style.FontSize.Value).Append("pt;");
        }

        if (style.Background.HasValue)
        {
            sb.Append("background:").Append(ColorPalette.ToHex(style.Background.Value)).Append(';');
        }

        return sb.Length == 0 ? string.Empty : $" style=\"{sb}\"";
    }

    /// <summary>字族回退链 → CSS font-family；末项是通用族，保证总有可用字体（标准 8.5）。</summary>
    private static string BuildFontFamily(IReadOnlyList<string> chain)
    {
        var parts = chain.Select(name => name switch
        {
            "sans" => "system-ui, \"Segoe UI\", \"Microsoft YaHei\", sans-serif",
            "mono" => "ui-monospace, Consolas, monospace",
            "serif" => "\"Source Han Serif SC\", SimSun, serif",
            _ => "\"" + name + "\"",
        });
        return string.Join(", ", parts);
    }

    /// <summary>
    /// 水印层（标准 8.5）：铺满整篇的淡色文字，`position: fixed` 保证滚动时始终覆盖；
    /// 打印主题下按 8.5 省略（改由主题决定）。
    /// </summary>
    private static string BuildWatermark(DocumentStyleBlock? style, string themeName)
    {
        if (style?.Watermark is not { } watermark || string.Equals(themeName, "print", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return new StringBuilder()
            .Append("<div class=\"prt-watermark\" aria-hidden=\"true\" style=\"position:fixed;inset:0;")
            .Append("display:flex;align-items:center;justify-content:center;pointer-events:none;overflow:hidden;z-index:0;\">")
            .Append("<span style=\"transform:rotate(").Append(watermark.Angle).Append("deg);")
            .Append("opacity:").Append(watermark.Opacity.ToString("0.##", CultureInfo.InvariantCulture)).Append(';')
            .Append("color:").Append(ColorPalette.ToHex(watermark.Color)).Append(';')
            .Append("font-size:").Append(watermark.Size).Append("pt;white-space:nowrap;\">")
            .Append(Escape(watermark.Text))
            .Append("</span></div>\n")
            .ToString();
    }

    private readonly StringBuilder _sb;    private readonly PrtDocument _document;
    private readonly PrtTheme _theme;

    private HtmlRenderer(StringBuilder sb, PrtDocument document, PrtTheme theme)
    {
        _sb = sb;
        _document = document;
        _theme = theme;
    }

    private void WriteBlocks(IEnumerable<PrtBlock> blocks)
    {
        foreach (var block in blocks)
        {
            WriteBlock(block);
        }
    }

    /// <summary>
    /// 叶子块（标题 / 段落 / 列表 / 引用 / 代码 / 分隔线 / 两种表格）的 HTML 输出。
    /// 由 <see cref="WriteBlock"/> 先问一次：命中即写完返回 true。
    /// </summary>
    private bool TryWriteLeafBlock(PrtBlock block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                _sb.Append("<h").Append(heading.Level).Append(" class=\"prt-heading\">")
                    .Append(NumberPrefix(heading.AssignedNumber))
                    .Append(Escape(heading.PlainText))
                    .Append("</h").Append(heading.Level).Append(">\n");
                return true;

            case ParagraphBlock paragraph:
                _sb.Append("<p>");
                AppendInlines(paragraph.Inlines);
                _sb.Append("</p>\n");
                return true;

            case ListBlock list:
                WriteList(list);
                return true;

            case QuoteBlock quote:
                _sb.Append("<blockquote>\n");
                WriteBlocks(quote.Children);
                _sb.Append("</blockquote>\n");
                return true;

            case CodeBlock code:
                _sb.Append("<pre class=\"prt-code\"><code");
                if (!string.IsNullOrEmpty(code.Language))
                {
                    _sb.Append(" class=\"language-").Append(Escape(code.Language)).Append('"');
                }
                _sb.Append('>').Append(Escape(code.Code)).Append("</code></pre>\n");
                return true;

            case ThematicBreakBlock:
                _sb.Append("<hr>\n");
                return true;

            case PipeTableBlock pipe:
                WriteTable(pipe.Table, null, null);
                return true;

            case TableBlock table:
                WriteTable(table.Table, table.Caption, table.AssignedNumber);
                return true;

            default:
                return false;
        }
    }

    private void WriteBlock(PrtBlock block)
    {
        if (TryWriteLeafBlock(block))
        {
            return;
        }

        switch (block)
        {
            case SemanticBlock semantic:
                WriteSemantic(semantic);
                break;

            case LayoutBlock layout:
                WriteLayout(layout);
                break;

            case SectionBlock section:
                WriteSection(section);
                break;

            case SummaryBlock summary:
                _sb.Append("<div class=\"prt-summary\">\n");
                WriteBlocks(summary.Children);
                _sb.Append("</div>\n");
                break;

            case TextStyleBlock text:
                WriteTextStyle(text);
                break;

            case AlignBlock align:
                WriteAlign(align);
                break;

            default:
                TryWriteMediaBlock(block);
                break;
        }
    }

    /// <summary>样式块（`::: text`）：把颜色 / 字号 / 对齐 / 粗斜体 / 删除线写成行内 style。</summary>
    private void WriteTextStyle(TextStyleBlock text)
    {
        _sb.Append("<div class=\"prt-text\" style=\"")
            .Append(text.Color.HasValue ? $"color:{ColorPalette.ToHex(text.Color.Value)};" : string.Empty)
            .Append(text.Size.HasValue ? $"font-size:{ColorPalette.FontSizeEm(text.Size.Value)};" : string.Empty)
            .Append(text.Align.HasValue ? $"text-align:{AlignmentName(text.Align.Value)};" : string.Empty)
            .Append(text.Bold ? "font-weight:bold;" : string.Empty)
            .Append(text.Italic ? "font-style:italic;" : string.Empty)
            .Append(text.Strike ? "text-decoration:line-through;" : string.Empty)
            .Append("\">\n");
        WriteBlocks(text.Children);
        _sb.Append("</div>\n");
    }

    /// <summary>对齐块（`::: align`）：包一层带 text-align 的 div。</summary>
    private void WriteAlign(AlignBlock align)
    {
        _sb.Append("<div class=\"prt-align\" style=\"text-align:")
            .Append(AlignmentName(align.Align)).Append(";\">\n");
        WriteBlocks(align.Children);
        _sb.Append("</div>\n");
    }

    /// <summary>
    /// 媒体块（插图 / 公式 / 计算 / 未知块）。插图保持"块体只读"：只输出引用与题注，
    /// 不解释图片内容；公式与计算块按第 13 章降级为源码。
    /// </summary>
    private void TryWriteMediaBlock(PrtBlock block)
    {
        switch (block)
        {
            case FigureBlock figure:
                _sb.Append("<figure class=\"prt-figure\"");
                if (!string.IsNullOrEmpty(figure.Id))
                {
                    _sb.Append(" id=\"").Append(Escape(figure.Id)).Append('"');
                }
                _sb.Append(">\n");
                _sb.Append("<img src=\"").Append(Escape(figure.Source ?? string.Empty)).Append("\" alt=\"")
                    .Append(Escape(figure.Alt ?? figure.Caption ?? string.Empty)).Append("\">\n");
                _sb.Append("<figcaption>图").Append(Escape(figure.AssignedNumber ?? string.Empty));
                if (!string.IsNullOrEmpty(figure.Caption))
                {
                    _sb.Append(": ").Append(Escape(figure.Caption));
                }
                _sb.Append("</figcaption>\n</figure>\n");
                WriteBlocks(figure.Children);
                break;

            // 公式：无 LaTeX 渲染环境时按第 13 章降级为代码块（标准 9.4）。
            case EquationBlock equation:
                _sb.Append("<div class=\"prt-equation\"");
                if (!string.IsNullOrEmpty(equation.Id))
                {
                    _sb.Append(" id=\"").Append(Escape(equation.Id)).Append('"');
                }
                _sb.Append(">\n<span class=\"prt-equation-number\">式(")
                    .Append(Escape(equation.AssignedNumber ?? string.Empty)).Append(")</span>\n")
                    .Append("<pre class=\"prt-code\"><code>").Append(Escape(equation.Source))
                    .Append("</code></pre>\n</div>\n");
                break;

            // 【计算】`run` / `func` 已由计算引擎执行，结果写在正文端口处；组件块导出为静态控件。
            case ComputationBlock computation:
                if (PrtComputation.ComponentFor(_document, computation) is { } component)
                {
                    AppendComponent(component);
                    break;
                }

                _sb.Append("<div class=\"prt-computation\">\n")
                    .Append("<p class=\"prt-computation-note\">计算块已执行，结果显示在正文对应端口的原位；以下保留源码以便核对。</p>\n")
                    .Append("<pre class=\"prt-code language-prta\"><code>").Append(Escape(computation.Source))
                    .Append("</code></pre>\n</div>\n");
                break;

            case UnknownBlock unknown:
                _sb.Append("<pre class=\"prt-unknown\">").Append(Escape(unknown.Body)).Append("</pre>\n");
                break;

            // meta / refs / theme 属于「元信息块」，本身不产生正文内容。
            case MetaBlock:
            case RefsBlock:
            case ThemeBlock:
            case DocumentStyleBlock:
                break;
        }
    }

    /// <summary>
    /// 交互组件（15.8）的 HTML 形态：按组件类型输出同形的静态控件。
    /// <para>
    /// HTML 是**导出物**，事件处理器跑在阅读器里，导出的网页没有计算引擎可调，
    /// 因此这里一律 <c>disabled</c> 并注明「静态呈现」——让读者一眼知道该去哪儿点，
    /// 而不是给出一个点了没反应的按钮。
    /// </para>
    /// </summary>
    private void AppendComponent(PrtaComponent component)
    {
        var label = string.IsNullOrWhiteSpace(component.Label) ? component.Id : component.Label;
        var echo = PrtComputation.TryReadBinding(_document, component, out var value) ? value : null;
        var echoText = echo?.ToDisplayText() ?? string.Empty;

        _sb.Append("<div class=\"prtui\">\n");
        switch (component.Ui)
        {
            case "button":
                _sb.Append("<button type=\"button\" disabled>").Append(Escape(label)).Append("</button>");
                break;
            case "input":
                _sb.Append("<label>").Append(Escape(label)).Append(" <input type=\"text\" disabled value=\"")
                    .Append(Escape(echoText)).Append("\"></label>");
                break;
            case "checkbox":
                _sb.Append("<label><input type=\"checkbox\" disabled")
                    .Append(echo is { Kind: PrtaValueKind.Boolean, Boolean: true } ? " checked" : string.Empty)
                    .Append("> ").Append(Escape(label)).Append("</label>");
                break;
            case "select":
                _sb.Append("<label>").Append(Escape(label)).Append(" <select disabled>");
                foreach (var option in component.Options)
                {
                    _sb.Append("<option");
                    if (string.Equals(option, echoText, StringComparison.Ordinal))
                    {
                        _sb.Append(" selected");
                    }

                    _sb.Append('>').Append(Escape(option)).Append("</option>");
                }

                _sb.Append("</select></label>");
                break;
            default:
                _sb.Append("<span>").Append(Escape(label)).Append("</span>");
                break;
        }

        _sb.Append("\n<p class=\"prtui-note\">交互组件（HTML 导出为静态呈现，事件请在本实现的阅读器中触发）。</p>\n</div>\n");
    }

    private void WriteSemantic(SemanticBlock semantic)
    {
        var name = SemanticNaming.CssName(semantic.Kind);
        _sb.Append("<div class=\"prt-callout prt-callout-").Append(name).Append("\">\n");
        _sb.Append("<p class=\"prt-callout-title\">").Append(Escape(SemanticNaming.Label(semantic.Kind)));
        if (!string.IsNullOrEmpty(semantic.Title))
        {
            _sb.Append(" · ").Append(Escape(semantic.Title));
        }
        _sb.Append("</p>\n");
        WriteBlocks(semantic.Children);
        _sb.Append("</div>\n");
    }

    private void WriteSection(SectionBlock section)
    {
        var level = Math.Clamp(section.NumberLevel, 1, 6);
        _sb.Append("<section class=\"prt-section\"");
        if (!string.IsNullOrEmpty(section.Id))
        {
            _sb.Append(" id=\"").Append(Escape(section.Id)).Append('"');
        }
        _sb.Append(">\n<h").Append(level).Append(" class=\"prt-section-title\">")
            .Append(NumberPrefix(section.AssignedNumber))
            .Append(Escape(section.Title ?? string.Empty))
            .Append("</h").Append(level).Append(">\n");
        WriteBlocks(section.Children);
        _sb.Append("</section>\n");
    }

    private void WriteLayout(LayoutBlock layout)
    {
        switch (layout.Kind)
        {
            case LayoutKind.Columns:
                _sb.Append("<div class=\"prt-columns\" style=\"--prt-cols:")
                    .Append(Math.Max(1, layout.Columns)).Append(";\">\n");
                foreach (var column in layout.ColumnItems)
                {
                    _sb.Append("<div class=\"prt-column\">\n");
                    WriteBlocks(column.Children);
                    _sb.Append("</div>\n");
                }
                _sb.Append("</div>\n");
                break;

            case LayoutKind.Collapse:
                _sb.Append("<details class=\"prt-collapse\"")
                    .Append(layout.DefaultOpen ? " open" : string.Empty).Append(">\n<summary>")
                    .Append(Escape(layout.Title ?? "详情")).Append("</summary>\n");
                WriteBlocks(layout.Children);
                _sb.Append("</details>\n");
                break;

            case LayoutKind.Tabs:
            {
                var group = Guid.NewGuid().ToString("N")[..8];
                _sb.Append("<div class=\"prt-tabs\">\n");
                for (var i = 0; i < layout.TabItems.Count; i++)
                {
                    _sb.Append("<input type=\"radio\" name=\"prt-tab-").Append(group).Append("\" id=\"prt-tab-")
                        .Append(group).Append('-').Append(i).Append('"')
                        .Append(i == 0 ? " checked" : string.Empty).Append(">\n")
                        .Append("<label for=\"prt-tab-").Append(group).Append('-').Append(i).Append("\">")
                        .Append(Escape(layout.TabItems[i].Name ?? $"标签 {i + 1}")).Append("</label>\n");
                }
                for (var i = 0; i < layout.TabItems.Count; i++)
                {
                    _sb.Append("<div class=\"prt-tab-panel\">\n");
                    WriteBlocks(layout.TabItems[i].Children);
                    _sb.Append("</div>\n");
                }
                _sb.Append("</div>\n");
                break;
            }
        }
    }

    private void WriteList(ListBlock list)
    {
        var tag = list.Ordered ? "ol" : "ul";
        _sb.Append('<').Append(tag);
        if (list.Ordered && list.StartNumber > 1)
        {
            _sb.Append(" start=\"").Append(list.StartNumber).Append('"');
        }
        _sb.Append(">\n");
        foreach (var item in list.Items)
        {
            _sb.Append("<li");
            if (item.IsTask)
            {
                _sb.Append(" class=\"prt-task\"");
            }
            _sb.Append('>');
            if (item.IsTask)
            {
                _sb.Append("<input type=\"checkbox\" disabled")
                    .Append(item.IsChecked ? " checked" : string.Empty).Append("> ");
            }
            AppendInlines(item.Inlines);
            WriteBlocks(item.Children);
            _sb.Append("</li>\n");
        }
        _sb.Append("</").Append(tag).Append(">\n");
    }

}
