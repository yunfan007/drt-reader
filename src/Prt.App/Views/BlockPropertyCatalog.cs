using System.Globalization;
using Prt.Core;
using Prt.Core.Editing;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>
/// 「块类型 → 可编辑属性」字段表（需求 D-6）。
/// <para>
/// 字段只覆盖**块头行上的参数**：块体里的内容（如插图的 `alt` / `source`，它们来自块体内的
/// 图片语法）不在其中——改块体不属于「重写块头行」这条路径，混在一起会让写回区间变得不可控。
/// </para>
/// <para>
/// 参数名一律取自解析器的白名单（<c>BlockParser.ValidateParameters</c> 与各 `GetParam` 调用），
/// 写出未在白名单内的名字会产生「未知参数」诊断。
/// </para>
/// </summary>
internal static class BlockPropertyCatalog
{
    private static readonly string[] NumberingStyles = { "mixed", "cn", "arabic", "roman", "none" };

    private static readonly string[] FontSizes = { "small", "normal", "large", "xlarge" };

    private static readonly string[] Alignments = { "left", "center", "right", "justify" };

    /// <summary>整表对齐（`::: table align=`）：解析器只认 left / center / right。</summary>
    private static readonly string[] TableAlignments = { "left", "center", "right" };

    private static readonly string[] ColorNames =
        Array.ConvertAll(Enum.GetValues<NamedColor>(), ColorPalette.ToName);

    /// <summary>面板标题：块类型的中文名。</summary>
    public static string TitleOf(PrtBlock block) => block switch
    {
        SectionBlock => "章节块",
        TableBlock => "表格块",
        PipeTableBlock => "管道表",
        FigureBlock => "插图块",
        EquationBlock => "公式块",
        CodeBlock => "代码块",
        SemanticBlock semantic => "提示框（" + semantic.Kind.ToString().ToLowerInvariant() + "）",
        SummaryBlock => "摘要块",
        LayoutBlock { Kind: LayoutKind.Columns } => "分栏块",
        LayoutBlock { Kind: LayoutKind.Tabs } => "标签页块",
        LayoutBlock => "折叠块",
        TextStyleBlock => "样式块",
        AlignBlock => "对齐块",
        ParagraphBlock => "段落",
        HeadingBlock => "标题",
        QuoteBlock => "引用块",
        ListBlock => "列表",
        _ => block.GetType().Name,
    };

    /// <summary>
    /// 列出该块可编辑的属性字段。
    /// <para>
    /// <paramref name="hasTitleParameter"/> 与 <paramref name="hasFreeText"/> 由调用方从**块头原文**探得，
    /// 用于决定标题字段的落点（自由文本优先于 `title=` 参数）。
    /// </para>
    /// </summary>
    public static IReadOnlyList<PropertyField> Describe(
        PrtBlock block,
        bool hasTitleParameter,
        bool hasFreeText,
        string? headerLine = null)
    {
        ArgumentNullException.ThrowIfNull(block);

        var fields = new List<PropertyField>();
        DescribeFields(block, fields, hasTitleParameter, hasFreeText, headerLine);
        return fields;
    }

    /// <summary>按块类型把可编辑字段填进 <paramref name="fields"/>（属性面板的唯一分派处）。</summary>
    private static void DescribeFields(
        PrtBlock block,
        List<PropertyField> fields,
        bool hasTitleParameter,
        bool hasFreeText,
        string? headerLine)
    {
        switch (block)
        {
            case SectionBlock section:
                fields.Add(Text("id", "锚点 ID", section.Id));
                fields.Add(TitleField(section.Title, hasTitleParameter, hasFreeText));
                fields.Add(Choice(
                    "numeration",
                    "章节编号样式",
                    NumberingText(section.Numeration),
                    NumberingStyles));
                fields.Add(Boolean("toc", "列入目录", section.IncludeInToc));
                break;

            case TableBlock table:
                fields.Add(Text("id", "锚点 ID", table.Id));
                fields.Add(Text("caption", "题注", table.Caption));
                fields.Add(Choice("align", "整表对齐", TableAlignText(table.TableAlign), TableAlignments));
                break;

            case FigureBlock figure:
                fields.Add(Text("id", "锚点 ID", figure.Id));
                fields.Add(Text("caption", "题注", figure.Caption));

                // §4.6 第 1 行：插图的对齐。标准 9.4 只给 figure 定义了 id / caption，
                // 对齐用行内块头参数 `align=left|center|right` 表达（解析器认这个参数，
                // 与 `::: table align=center` 同一形态）；**宽度标准未定义**，故不提供（见《符合性声明》不支持项）。
                fields.Add(Choice("align", "插图对齐", FigureAlignText(headerLine), FigureAlignments));
                break;

            case EquationBlock equation:
                fields.Add(Text("id", "锚点 ID", equation.Id));
                fields.Add(Text("caption", "题注", equation.Caption));
                break;

            case CodeBlock code:
                fields.Add(Text("lang", "语言", code.Language));
                break;

            case TabBlock tab:
                // 标签页名（`::: tab name="…"`）：§4.5「标签页名支持就地双击改名」的属性面板那一半。
                fields.Add(Text("name", "标签页名", tab.Name));
                break;

            case ComputationBlock computation:
                // 计算块首行"类型名之后"的那一段（`分数 = 85` / `条件` / `3`）：它是任意表达式，
                // 按整段替换写回（见 BlockHeaderWriter.TryReplaceHeaderBody），不拆成 k="v" 参数。
                fields.Add(new PropertyField(
                    "header",
                    "首行参数（类型名之后）",
                    PropertyFieldKind.Text,
                    computation.Header,
                    Array.Empty<string>(),
                    BareFlag: false,
                    PropertyFieldTarget.FreeText));
                break;

            case SemanticBlock semantic:
                // 提示框的类型（`::: note` → `::: warning`）不在本版范围内：
                // 改类型名要连带改写结束围栏，属于结构级变更，与「只重写块头行」不是一回事。
                fields.Add(TitleField(semantic.Title, hasTitleParameter, hasFreeText));
                break;

            case LayoutBlock { Kind: LayoutKind.Columns } columns:
                fields.Add(Text(
                    "cols",
                    "栏数",
                    columns.Columns.ToString(CultureInfo.InvariantCulture)));
                break;

            case LayoutBlock { Kind: LayoutKind.Collapse } collapse:
                fields.Add(Text("title", "标题", collapse.Title));
                fields.Add(Boolean("default-open", "默认展开", collapse.DefaultOpen));
                break;

            case TextStyleBlock textStyle:
                DescribeTextStyleFields(fields, textStyle);
                break;

            default:
                break;
        }
    }

    /// <summary>样式块（`::: text`）的六个字段：颜色 / 字号 / 对齐 / 粗体 / 斜体 / 删除线。</summary>
    private static void DescribeTextStyleFields(List<PropertyField> fields, TextStyleBlock textStyle)
    {
        fields.Add(Choice("color", "前景色", ColorText(textStyle.Color), ColorNames));
        fields.Add(Choice("size", "字号", SizeText(textStyle.Size), FontSizes));
        fields.Add(Choice("align", "对齐", AlignText(textStyle.Align), Alignments));
        fields.Add(Boolean("bold", "加粗", textStyle.Bold));
        fields.Add(Boolean("italic", "斜体", textStyle.Italic));
        fields.Add(Boolean("strike", "删除线", textStyle.Strike));
    }

    /// <summary>
    /// 标题字段：落点是 `title=` 参数还是块头自由文本。
    /// <para>
    /// 解析器取标题时自由文本优先（`Title = FreeText ?? title=`），因此**已有自由文本就只能改自由文本**：
    /// 此时另加 `title=` 参数不会生效（旧自由文本仍在，标题照旧）。
    /// </para>
    /// </summary>
    private static PropertyField TitleField(string? title, bool hasTitleParameter, bool hasFreeText)
        => new(
            "title",
            "标题",
            PropertyFieldKind.Text,
            title ?? string.Empty,
            Array.Empty<string>(),
            BareFlag: false,
            !hasTitleParameter && hasFreeText ? PropertyFieldTarget.FreeText : PropertyFieldTarget.Parameter);

    private static PropertyField Text(string name, string label, string? value)
        => new(name, label, PropertyFieldKind.Text, value ?? string.Empty, Array.Empty<string>(), false, PropertyFieldTarget.Parameter);

    private static PropertyField Choice(string name, string label, string value, string[] options)
        => new(name, label, PropertyFieldKind.Choice, value, options, false, PropertyFieldTarget.Parameter);

    private static PropertyField Boolean(string name, string label, bool value)
        => new(name, label, PropertyFieldKind.Bool, value ? "true" : "false", Array.Empty<string>(), true, PropertyFieldTarget.Parameter);

    /// <summary>编号样式的文本写法；未声明时为空（界面显示为「默认」）。</summary>
    private static string NumberingText(NumberingStyle? style) => style switch
    {
        NumberingStyle.Mixed => "mixed",
        NumberingStyle.Cn => "cn",
        NumberingStyle.Arabic => "arabic",
        NumberingStyle.Roman => "roman",
        NumberingStyle.None => "none",
        _ => string.Empty,
    };

    private static string SizeText(FontSizeScale? size) => size switch
    {
        FontSizeScale.Small => "small",
        FontSizeScale.Normal => "normal",
        FontSizeScale.Large => "large",
        FontSizeScale.XLarge => "xlarge",
        _ => string.Empty,
    };

    private static string AlignText(TextAlignment? align) => align switch
    {
        TextAlignment.Left => "left",
        TextAlignment.Center => "center",
        TextAlignment.Right => "right",
        TextAlignment.Justify => "justify",
        _ => string.Empty,
    };

    /// <summary>整表对齐的文本写法；未声明时为空（界面显示为「默认」）。</summary>
    private static string TableAlignText(TableAlignment? align) => align switch
    {
        TableAlignment.Center => "center",
        TableAlignment.Right => "right",
        TableAlignment.Left => "left",
        _ => string.Empty,
    };

    /// <summary>插图对齐的可选取值（与表格同一套词）。</summary>
    private static readonly string[] FigureAlignments = { "left", "center", "right" };

    /// <summary>
    /// 插图当前的对齐声明：从**块头原文**读 `align=`（标准 9.4 没有把对齐放进 figure 的语义参数表，
    /// 但解析器与读取层都按通用块头参数处理，与 `::: table align=…` 一致），未声明时为空。
    /// </summary>
    private static string FigureAlignText(string? headerLine)
    {
        if (string.IsNullOrEmpty(headerLine))
        {
            return string.Empty;
        }

        if (!BlockHeaderReader.TryGetParameterValueRange(headerLine, "align", out var start, out var length, out var quoted))
        {
            return string.Empty;
        }

        var value = headerLine.Substring(start, length);
        return quoted ? value.Trim('"', '\'') : value;
    }

    private static string ColorText(NamedColor? color)
        => color is { } value ? ColorPalette.ToName(value) : string.Empty;
}
