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
    /// <summary>把文档整篇序列化为 PRT 源码（行尾统一为 <c>\n</c>，末尾不含多余换行）。</summary>
    public static string ToSource(this PrtDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var builder = new StringBuilder(256);
        AppendBlocks(builder, document.Root.Children);
        return builder.ToString();
    }

    // ─────────────────────────────── 块级 ───────────────────────────────

    /// <summary>按序输出一组子块，块与块之间以单个空行分隔。</summary>
    private static void AppendBlocks(StringBuilder builder, IReadOnlyList<PrtBlock> blocks)
    {
        var first = true;
        foreach (var block in blocks)
        {
            if (!first)
            {
                builder.Append('\n');
            }

            AppendBlock(builder, block);
            first = false;
        }
    }

    /// <summary>
    /// 结构块里"直接成文"的那几种（标题 / 段落 / 列表 / 引用 / 代码 / 分隔线 / 两种表格）。
    /// 命中即写完返回 true；其余交给 <see cref="AppendBlock"/> 的 switch。
    /// </summary>
    private static bool TryAppendSimpleBlock(StringBuilder builder, PrtBlock block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                AppendHeading(builder, heading);
                return true;
            case ParagraphBlock paragraph:
                AppendInlines(builder, paragraph.Inlines);
                return true;
            case ListBlock list:
                AppendList(builder, list);
                return true;
            case QuoteBlock quote:
                AppendQuoted(builder, quote.Children);
                return true;
            case CodeBlock code:
                AppendCode(builder, code);
                return true;
            case ThematicBreakBlock:
                builder.Append("---");
                return true;
            case PipeTableBlock pipe:
                AppendPipeTable(builder, pipe.Table);
                return true;
            case TableBlock table:
                AppendFencedTable(builder, table);
                return true;
            default:
                return false;
        }
    }

    private static void AppendBlock(StringBuilder builder, PrtBlock block)
    {
        if (TryAppendSimpleBlock(builder, block))
        {
            return;
        }

        switch (block)
        {
            case SemanticBlock semantic:
                AppendSemantic(builder, semantic);
                break;
            case LayoutBlock layout:
                AppendLayout(builder, layout);
                break;
            case SectionBlock section:
                AppendSection(builder, section);
                break;
            case SummaryBlock summary:
                AppendFenced("summary", "::: end summary", builder, summary.Children);
                break;
            case MetaBlock meta:
                AppendMeta(builder, meta.Metadata);
                break;
            case RefsBlock refs:
                AppendRefs(builder, refs);
                break;
            case ThemeBlock theme:
                AppendTheme(builder, theme);
                break;
            case DocumentStyleBlock documentStyle:
                AppendDocumentStyle(builder, documentStyle);
                break;
            case TextStyleBlock text:
                AppendTextStyle(builder, text);
                break;
            case AlignBlock align:
                AppendFenced("align " + AlignmentName(align.Align), "::: end align", builder, align.Children);
                break;
            case FigureBlock figure:
                AppendFigure(builder, figure);
                break;
            case EquationBlock equation:
                AppendEquation(builder, equation);
                break;
            case ComputationBlock computation:
                // COMP 不支持：完整保留原源码（含开始行与结束行）。
                builder.Append(computation.Source);
                break;
            case UnknownBlock unknown:
                AppendUnknown(builder, unknown);
                break;
            default:
                // 未知块类型：尽量保留原始文本，避免丢内容。
                if (block.RawText is { Length: > 0 } raw)
                {
                    builder.Append(raw);
                }

                break;
        }
    }

    private static void AppendHeading(StringBuilder builder, HeadingBlock heading)
    {
        for (var i = 0; i < heading.Level; i++)
        {
            builder.Append('#');
        }

        builder.Append(' ');
        AppendInlines(builder, heading.Inlines);
    }

    private static void AppendList(StringBuilder builder, ListBlock list)
    {
        var index = 1;
        var ordinal = 0;
        foreach (var item in list.Items)
        {
            if (ordinal > 0)
            {
                builder.Append('\n');
            }

            ordinal++;
            builder.Append(ListMarker(item, list.Ordered, index));
            builder.Append(' ');
            AppendInlines(builder, item.Inlines);

            if (item.Children.Count > 0)
            {
                var sub = new StringBuilder();
                AppendBlocks(sub, item.Children);
                foreach (var line in sub.ToString().Split('\n'))
                {
                    builder.Append('\n').Append("  ");
                    builder.Append(line.TrimEnd());
                }
            }

            if (list.Ordered)
            {
                index++;
            }
        }
    }

    private static string ListMarker(ListItemBlock item, bool ordered, int index)
    {
        if (item.IsTask)
        {
            return "- [" + (item.IsChecked ? "x" : " ") + "]";
        }

        if (ordered)
        {
            var start = index;
            return (start).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";
        }

        return "-";
    }

    private static void AppendQuoted(StringBuilder builder, IReadOnlyList<PrtBlock> children)
    {
        var inner = new StringBuilder();
        AppendBlocks(inner, children);
        var lines = inner.ToString().Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
            }

            builder.Append("> ");
            builder.Append(lines[i].TrimEnd());
        }
    }

    private static void AppendCode(StringBuilder builder, CodeBlock code)
    {
        builder.Append("```");
        if (!string.IsNullOrEmpty(code.Language))
        {
            builder.Append(code.Language);
        }

        builder.Append('\n');
        builder.Append(code.Code.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (code.Code.Length > 0 && !code.Code.EndsWith('\n'))
        {
            builder.Append('\n');
        }

        builder.Append("```");
    }

    /// <summary>缩进到目标列（用于段落文本做软换行的简单对齐；此处保留）。</summary>
    private static void AppendFenced(string opener, string? closer, StringBuilder builder, IReadOnlyList<PrtBlock> children)
    {
        builder.Append("::: ").Append(opener);
        var inner = new StringBuilder();
        AppendBlocks(inner, children);
        if (inner.Length > 0)
        {
            builder.Append('\n').Append(inner.ToString().TrimEnd('\n'));
        }

        builder.Append('\n').Append(closer ?? "::: end");
    }

    // 以下为带参数名的围栏块：各自拼开始行参数。

    private static void AppendSemantic(StringBuilder builder, SemanticBlock semantic)
    {
        var opener = SemanticName(semantic.Kind);
        if (semantic.Kind == SemanticKind.Definition && !string.IsNullOrEmpty(semantic.Title))
        {
            opener += " " + semantic.Title;
        }

        AppendFenced(opener, "::: end " + SemanticName(semantic.Kind), builder, semantic.Children);
    }

    private static void AppendLayout(StringBuilder builder, LayoutBlock layout)
    {
        switch (layout.Kind)
        {
            case LayoutKind.Columns:
                AppendColumns(builder, layout);
                break;
            case LayoutKind.Collapse:
            {
                var opener = "collapse";
                if (!string.IsNullOrEmpty(layout.Title))
                {
                    opener += " title=\"" + layout.Title + "\"";
                }

                opener += layout.DefaultOpen ? "" : " default-open=false";
                AppendFenced(opener, "::: end collapse", builder, layout.Children);
                break;
            }
            case LayoutKind.Tabs:
                AppendTabs(builder, layout);
                break;
        }
    }

    private static void AppendColumns(StringBuilder builder, LayoutBlock layout)
    {
        builder.Append("::: columns cols=").Append(layout.Columns);
        foreach (var column in layout.ColumnItems)
        {
            builder.Append("\n::: column");
            var inner = new StringBuilder();
            AppendBlocks(inner, column.Children);
            if (inner.Length > 0)
            {
                builder.Append('\n').Append(inner.ToString().TrimEnd('\n'));
            }

            builder.Append("\n::: end column");
        }

        builder.Append("\n::: end columns");
    }

    private static void AppendTabs(StringBuilder builder, LayoutBlock layout)
    {
        builder.Append("::: tabs");
        foreach (var tab in layout.TabItems)
        {
            builder.Append("\n::: tab");
            if (!string.IsNullOrEmpty(tab.Name))
            {
                builder.Append(" name=\"").Append(tab.Name).Append('"');
            }

            var inner = new StringBuilder();
            AppendBlocks(inner, tab.Children);
            if (inner.Length > 0)
            {
                builder.Append('\n').Append(inner.ToString().TrimEnd('\n'));
            }

            builder.Append("\n::: end tab");
        }

        builder.Append("\n::: end tabs");
    }

    private static void AppendSection(StringBuilder builder, SectionBlock section)
    {
        var args = new List<string> { "section" };
        if (!string.IsNullOrEmpty(section.Id))
        {
            args.Add("id" + "=\"" + section.Id + "\"");
        }

        if (!string.IsNullOrEmpty(section.Title))
        {
            args.Add("title=\"" + section.Title + "\"");
        }

        if (section.Numeration is { } num)
        {
            args.Add("numeration=\"" + NumberingName(num) + "\"");
        }

        if (!section.IncludeInToc)
        {
            args.Add("include-in-toc=false");
        }

        var opener = string.Join(" ", args);
        builder.Append("::: ").Append(opener);
        // 章节允许「标题即单行正文」的自由文本形态：单子块且无显式 title 时，直接把内容跟在开始行。
        var inner = new StringBuilder();
        AppendBlocks(inner, section.Children);
        if (inner.Length > 0)
        {
            builder.Append('\n').Append(inner.ToString().TrimEnd('\n'));
        }

        builder.Append("\n::: end section");
    }

    private static void AppendPipeTable(StringBuilder builder, TableModel table)
    {
        // 对齐分隔行（10.1）；TableModel 的 Alignments 可能为空，退化成默认 :-- 。
        var alignments = table.Alignments;
        var columnCount = Math.Max(1, table.ColumnCount);

        void EmitRow(bool header)
        {
            var row = header
                ? (table.HeaderRows.Count > 0 ? table.HeaderRows[0] : null)
                : (table.BodyRows.FirstOrDefault());
            if (row is null)
            {
                return;
            }

            builder.Append('|');
            for (var i = 0; i < columnCount; i++)
            {
                var cell = i < row.Cells.Count ? row.Cells[i] : null;
                builder.Append(' ').Append(cell?.RawText.Trim() ?? string.Empty).Append(" |");
            }
        }

        EmitRow(true);
        builder.Append('\n').Append('|');
        for (var i = 0; i < columnCount; i++)
        {
            var a = i < alignments.Count ? alignments[i] : null;
            builder.Append(' ').Append(SeparatorCell(a)).Append(" |");
        }

        foreach (var row in table.BodyRows)
        {
            builder.Append('\n').Append('|');
            for (var i = 0; i < columnCount; i++)
            {
                var cell = i < row.Cells.Count ? row.Cells[i] : null;
                builder.Append(' ').Append(cell?.RawText.Trim() ?? string.Empty).Append(" |");
            }
        }
    }

    private static string SeparatorCell(TableAlignment? alignment) => alignment switch
    {
        TableAlignment.Left => ":---",
        TableAlignment.Center => ":---:",
        TableAlignment.Right => "---:",
        _ => "---",
    };

    private static void AppendFencedTable(StringBuilder builder, TableBlock table)
    {
        var args = new List<string> { "table" };
        if (!string.IsNullOrEmpty(table.Id))
        {
            args.Add("id" + "=\"" + table.Id + "\"");
        }

        if (!string.IsNullOrEmpty(table.Caption))
        {
            args.Add("caption=\"" + table.Caption + "\"");
        }

        if (table.TableAlign is { } alignment)
        {
            args.Add("align=\"" + CellAlignmentName(alignment) + "\"");
        }

        builder.Append("::: ").Append(string.Join(" ", args)).Append('\n');
        var tableText = new StringBuilder();
        AppendPipeTable(tableText, table.Table);
        builder.Append(tableText.ToString().TrimEnd('\n'));
        builder.Append("\n::: end table");
    }

    private static void AppendTextStyle(StringBuilder builder, TextStyleBlock text)
    {
        var args = new List<string> { "text" };
        if (text.Color is { } color)
        {
            args.Add("color=\"" + ColorName(color) + "\"");
        }

        if (text.Size is { } size)
        {
            args.Add("size=\"" + SizeName(size) + "\"");
        }

        if (text.Align is { } alignment)
        {
            args.Add("align=\"" + AlignmentName(alignment) + "\"");
        }

        if (text.Bold)
        {
            args.Add("bold=true");
        }

        if (text.Italic)
        {
            args.Add("italic=true");
        }

        if (text.Strike)
        {
            args.Add("strike=true");
        }

        AppendFenced(string.Join(" ", args), "::: end text", builder, text.Children);
    }

    private static void AppendFigure(StringBuilder builder, FigureBlock figure)
    {
        var args = new List<string> { "figure" };
        if (!string.IsNullOrEmpty(figure.Id))
        {
            args.Add("id" + "=\"" + figure.Id + "\"");
        }

        if (!string.IsNullOrEmpty(figure.Caption))
        {
            args.Add("caption=\"" + figure.Caption + "\"");
        }

        if (!string.IsNullOrEmpty(figure.Alt))
        {
            args.Add("alt=\"" + figure.Alt + "\"");
        }

        if (!string.IsNullOrEmpty(figure.Source))
        {
            args.Add("src=\"" + figure.Source + "\"");
        }

        builder.Append("::: ").Append(string.Join(" ", args));
        var inner = new StringBuilder();
        if (!string.IsNullOrEmpty(figure.Source))
        {
            inner.Append("![").Append(figure.Alt ?? string.Empty).Append("](").Append(figure.Source).Append(')');
        }

        if (figure.Children.Count > 0)
        {
            if (inner.Length > 0)
            {
                inner.Append('\n');
            }

            var children = new StringBuilder();
            AppendBlocks(children, figure.Children);
            inner.Append(children.ToString().TrimEnd('\n'));
        }

        if (inner.Length > 0)
        {
            builder.Append('\n').Append(inner.ToString().TrimEnd('\n'));
        }

        builder.Append("\n::: end figure");
    }

}
