using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

/// <summary>
/// 虚拟预览的逐块渲染器（《虚拟化改造方案》M2a）。
/// <para>
/// 与 <see cref="PreviewBuilder"/>（整篇 <see cref="System.Windows.Documents.FlowDocument"/>，
/// 打印 / 导出 / 自检快照继续使用）并列：本类把「一个列表项」渲染成一块独立的
/// <see cref="FrameworkElement"/>，由 <see cref="Prt.App.Views.VirtualPreview"/> 的虚拟化面板
/// 只实例化视口内的若干项——滚动大文档时不再整篇参与 measure。
/// </para>
/// <para>
/// M2a 范围：段落 / 标题 / 分隔线 / 代码块 / 引用 / 列表（含任务清单复选框）为真实渲染；
/// 章节块按「标题 + 递归子块」最小真实渲染（结构块承载正文主体，降级卡片会把内容藏起来）；
/// 其余块降级为「类型标签 + 纯文本卡片」（内容不丢，样式化渲染在 M2b 补齐）。
/// 行内格式复用 <see cref="PreviewBuilder"/> 的行内渲染（单一实现），主题配色沿用
/// <see cref="PreviewStyle"/>——深色界面下预览随界面走深色的语义不变。
/// </para>
/// </summary>
internal sealed partial class VirtualPreviewBuilder
{
    private List<TocEntry> FilterToc(int? depth, string mode)
    {
        var result = new List<TocEntry>();
        var structure = _inlines.Structure;
        if (structure is null)
        {
            return result;
        }

        foreach (var entry in structure.Toc)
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

    // ─────────────────────────────── 文本与排版辅助 ───────────────────────────────

    /// <summary>按正文排版构造一个可换行的文本块（行高与 FlowDocument 版一致）。</summary>
    private TextBlock BlockText(IEnumerable<PrtInline> inlines)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            LineHeight = _style.BodyFontSize * 1.65,
            Foreground = _style.Text,
        };
        _inlines.AppendInlines(text.Inlines, inlines);
        return text;
    }

    /// <summary>降级卡的类型标签与纯文本内容（模型侧提取，不触碰任何 WPF 文档对象）。</summary>
    private static (string Label, string Body) Describe(PrtBlock block) => block switch
    {
        PipeTableBlock pipe => ("表格（管道表）", TableText(pipe.Table)),
        TableBlock table => ("表格（" + (table.Caption ?? "完整表格") + "）", TableText(table.Table)),
        SemanticBlock semantic => ("语义块（" + semantic.Kind + (semantic.Title is null ? string.Empty : "：" + semantic.Title) + "）", BlocksText(semantic.Children)),
        LayoutBlock layout => ("布局块（" + layout.Kind + "）", BlocksText(layout.Children.Count > 0
            ? layout.Children
            : layout.ColumnItems.Cast<PrtBlock>().Concat(layout.TabItems))),
        FigureBlock figure => ("插图（" + (figure.Caption ?? figure.Alt ?? figure.Source ?? "无题注") + "）", figure.Source ?? string.Empty),
        EquationBlock equation => ("公式（" + (equation.AssignedNumber ?? equation.Caption ?? "未编号") + "）", equation.Source),
        ComputationBlock computation => (ComputationBlockLabel(computation), computation.Source),
        UnknownBlock unknown => ("未知块（" + unknown.TypeName + "）", unknown.Body),
        SummaryBlock summary => ("摘要", BlocksText(summary.Children)),
        TextStyleBlock textStyle => ("样式文本", BlocksText(textStyle.Children)),
        AlignBlock align => ("对齐文本", BlocksText(align.Children)),
        RefsBlock => ("引用注册表", string.Empty),
        MetaBlock => ("元数据", string.Empty),
        ThemeBlock => ("主题覆盖", string.Empty),
        DocumentStyleBlock => ("文档级样式", string.Empty),
        _ => (block.GetType().Name, string.Empty),
    };

    private static string ComputationBlockLabel(ComputationBlock block) => block.Kind switch
    {
        ComputationKind.Run => "计算（run，已执行，结果见正文端口）",
        ComputationKind.Func => "计算（func，被 CALL 时执行）",
        _ => "计算（" + block.Kind + "，非标准构造、未执行）",
    };

    private static string TableText(TableModel table)
    {
        var rows = new List<string>();
        foreach (var row in table.HeaderRows.Concat(table.BodyRows).Concat(table.FooterRows))
        {
            rows.Add(string.Join(" | ", row.Cells.Select(cell => InlineListText(cell.Inlines))));
        }
        return string.Join(Environment.NewLine, rows);
    }

    private static string BlocksText(IEnumerable<PrtBlock> blocks)
        => string.Join(Environment.NewLine, blocks.Select(BlockTextOf).Where(text => text.Length > 0));

    private static string BlockTextOf(PrtBlock block) => block switch
    {
        ParagraphBlock paragraph => InlineListText(paragraph.Inlines),
        HeadingBlock heading => InlineListText(heading.Inlines),
        CodeBlock code => code.Code,
        QuoteBlock quote => BlocksText(quote.Children),
        ListBlock list => string.Join(Environment.NewLine,
            list.Items.Select(item => (item.IsTask ? (item.IsChecked ? "[x] " : "[ ] ") : "- ") + InlineListText(item.Inlines))),
        SectionBlock section => (section.Title ?? string.Empty)
            + (section.Children.Count > 0 ? Environment.NewLine + BlocksText(section.Children) : string.Empty),
        ComputationBlock computation => computation.Source,
        UnknownBlock unknown => unknown.Body,
        _ => string.Empty,
    };

    private static string InlineListText(IEnumerable<PrtInline> inlines)
        => string.Concat(inlines.Select(InlineTextOf));

    private static string InlineTextOf(PrtInline inline) => inline switch
    {
        TextInline text => text.Text,
        LiteralInline literal => literal.Text,
        CodeInline code => code.Text,
        KbdInline kbd => kbd.Keys,
        DateLiteralInline date => date.Text,
        InterpolationInline interpolation => interpolation.LiteralText,
        FootnoteInline footnote => "[^" + footnote.Number + " " + footnote.Content + "]",
        RefInline reference => reference.ResolvedText ?? reference.DisplayText ?? "[[ref:" + reference.TargetId + "]]",
        TermLinkInline term => term.ResolvedText ?? term.DisplayText ?? term.Key,
        LinkInline link when link.IsImage => "[图片: " + (string.IsNullOrWhiteSpace(link.Alt) ? link.Url : link.Alt) + "]",
        LinkInline link => string.Concat(link.Children.Select(InlineTextOf)),
        LineBreakInline => " ",
        EmphasisInline emphasis => string.Concat(emphasis.Children.Select(InlineTextOf)),
        StrikeInline strike => string.Concat(strike.Children.Select(InlineTextOf)),
        HighlightInline highlight => string.Concat(highlight.Children.Select(InlineTextOf)),
        UnderlineInline underline => string.Concat(underline.Children.Select(InlineTextOf)),
        SuperscriptInline superscript => string.Concat(superscript.Children.Select(InlineTextOf)),
        SubscriptInline subscript => string.Concat(subscript.Children.Select(InlineTextOf)),
        ColorInline color => string.Concat(color.Children.Select(InlineTextOf)),
        BackgroundColorInline background => string.Concat(background.Children.Select(InlineTextOf)),
        SizeInline size => string.Concat(size.Children.Select(InlineTextOf)),

        // 端口就地显示：未回填（计算未开或未执行）时按 11.2 降级原文，回填后就是结果文本本身。
        OutputPortInline port => port.Executed ? port.Value ?? string.Empty : "output:" + port.PortId,
        _ => inline.RawText ?? string.Empty,
    };
}
