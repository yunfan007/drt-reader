using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Rendering.EditSurface;

/// <summary>
/// 按块类型创建富文本编辑面。
/// <para>
/// M1 覆盖文本类块：段落与标题。其余块类型在后续里程碑接入
/// （代码块 / 公式 → 等宽面；表格 → 单元格网格；布局块 → 分区递归）。
/// </para>
/// </summary>
internal static class EditSurfaceFactory
{
    /// <summary>该块类型当前是否支持可视化编辑。</summary>
    public static bool CanEdit(PrtBlock block)
        => block is ParagraphBlock or HeadingBlock or ListItemBlock or CodeBlock or EquationBlock or SectionBlock
           || block is FigureBlock { Caption.Length: > 0 };

    /// <summary>创建编辑面；类型不支持时返回 null。</summary>
    public static EditSurfaceSession? Create(PrtBlock block, PreviewStyle style, double viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(style);

        return block switch
        {
            ParagraphBlock paragraph => CreateTextBlock(paragraph.Inlines, style, viewportHeight, bottomMargin: 10d),
            // 列表条目的正文：标记与缩进在源码里原样保留，因此这里不含下边距（间距由行容器负责）。
            ListItemBlock item => CreateTextBlock(item.Inlines, style, viewportHeight, bottomMargin: 0d),
            HeadingBlock heading => CreateHeading(heading, style, viewportHeight),
            // 章节标题：标题是块头参数或自由文本，非行内标记，故按纯文本编辑（外表仍是标题排版）。
            // 标题来自块内标题行（既无 title= 也无自由文本）时无从定位，返回 null 由调用方提示。
            SectionBlock { Title.Length: > 0 } section => CreateSectionTitle(section, style, viewportHeight),
            // 插图题注：题注是块头 `caption=` 参数值，按纯文本编辑（不转义），只替换该参数值。
            // 图片本体与图下说明段落不受影响（图片本体按 D-8 只读）。
            FigureBlock { Caption.Length: > 0 } figure => CreateFigureCaption(figure, style, viewportHeight),
            // 代码块：外观对齐预览的代码卡片（语言标签 + 等宽正文本色）。
            CodeBlock code => CreateVerbatim(code.Code, style, viewportHeight, new VerbatimSkin(
                style.MonoFamily,
                13d,
                style.CodeText,
                style.CodeBackground,
                string.IsNullOrWhiteSpace(code.Language) ? null : code.Language,
                LabelIsMono: true)),
            // 公式块：预览当前按第 13 章降级为「标签 + 源码」卡片，编辑面据此对齐。
            EquationBlock equation => CreateVerbatim(equation.Source, style, viewportHeight, new VerbatimSkin(
                style.SansFamily,
                style.BodyFontSize - 1d,
                style.SubtleText,
                style.Surface,
                "公式（" + (equation.AssignedNumber ?? equation.Caption ?? "未编号") + "）",
                LabelIsMono: false)),
            _ => null,
        };
    }

    /// <summary>章节标题：以标题排版编辑**纯文本**标题（自动编号单独摆在左侧，不进入编辑内容）。</summary>
    private static EditSurfaceSession CreateSectionTitle(
        SectionBlock section,
        PreviewStyle style,
        double viewportHeight)
    {
        var level = Math.Clamp(section.NumberLevel, 1, style.HeadingSizes.Length);
        var baseline = new EditSurfaceBaseline(
            FontWeights.SemiBold,
            FontStyles.Normal,
            style.HeadingSize(level),
            style.SansFamily,
            style.Heading,
            Brushes.Transparent);

        var editor = CreateEditor(
            new[] { EditInline.NewText(section.Title ?? string.Empty) },
            style,
            baseline,
            viewportHeight,
            bottomMargin: 8d);

        var root = WrapHeadingChrome(editor, section.AssignedNumber, level, style, baseline);
        return new EditSurfaceSession(root, editor, baseline, EditSurfaceKind.PlainTitle);
    }

    /// <summary>
    /// 插图题注：以题注排版编辑**纯文本**题注（小字、次要色，与预览的题注行一致）。
    /// <para>
    /// 自动编号（`图N: `）单独摆在左侧且**不进入编辑内容**——它由渲染按块序分配、不属于
    /// `caption=` 的值，若混入编辑内容被写回源码，下次渲染会再叠加一遍编号。
    /// </para>
    /// </summary>
    private static EditSurfaceSession CreateFigureCaption(
        FigureBlock figure,
        PreviewStyle style,
        double viewportHeight)
    {
        var baseline = new EditSurfaceBaseline(
            FontWeights.Normal,
            FontStyles.Normal,
            12.5d,
            style.SansFamily,
            style.SubtleText,
            Brushes.Transparent);

        var editor = CreateEditor(
            new[] { EditInline.NewText(figure.Caption ?? string.Empty) },
            style,
            baseline,
            viewportHeight,
            bottomMargin: 0d);

        // 用 Grid 而非横向 StackPanel：横向 StackPanel 以无限宽测量子级，题注稍长就无法折行。
        var grid = new Grid
        {
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (!string.IsNullOrEmpty(figure.AssignedNumber))
        {
            var number = new TextBlock
            {
                Text = "图" + figure.AssignedNumber + ": ",
                FontSize = baseline.FontSize,
                Foreground = style.SubtleText,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(number, 0);
            grid.Children.Add(number);
        }

        editor.Margin = new Thickness(0);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);

        return new EditSurfaceSession(
            grid,
            editor,
            baseline,
            EditSurfaceKind.PlainTitle,
            PlainTitleSource.CaptionParameter);
    }

    /// <summary>逐字内容块的外观皮肤（与预览的对应卡片保持一致）。</summary>
    private sealed record VerbatimSkin(
        FontFamily Family,
        double FontSize,
        Brush Foreground,
        Brush Background,
        string? Label,
        bool LabelIsMono);

    /// <summary>
    /// 创建**逐字**编辑面（代码块 / 公式块）：内容不解析任何标记，提交时原样写回。
    /// <para>外观对齐预览中该块的呈现（代码卡片 / 降级卡片），以维持「所见即所得」。</para>
    /// </summary>
    private static EditSurfaceSession CreateVerbatim(
        string content,
        PreviewStyle style,
        double viewportHeight,
        VerbatimSkin skin)
    {
        var baseline = new EditSurfaceBaseline(
            FontWeights.Normal,
            FontStyles.Normal,
            skin.FontSize,
            skin.Family,
            skin.Foreground,
            Brushes.Transparent);

        var runs = new List<EditInline>();
        var lines = content.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                runs.Add(EditInline.NewLineBreak());
            }

            if (lines[i].Length > 0)
            {
                runs.Add(EditInline.NewText(lines[i]));
            }
        }

        var editor = CreateEditor(runs, style, baseline, viewportHeight, bottomMargin: 0d);

        var panel = new StackPanel();
        if (!string.IsNullOrWhiteSpace(skin.Label))
        {
            panel.Children.Add(new TextBlock
            {
                Text = skin.Label,
                FontFamily = skin.LabelIsMono ? style.MonoFamily : style.SansFamily,
                FontSize = skin.LabelIsMono ? 11d : 11.5d,
                FontWeight = skin.LabelIsMono ? FontWeights.Normal : FontWeights.SemiBold,
                Foreground = style.MutedText,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        panel.Children.Add(editor);

        var root = new Border
        {
            Background = skin.Background,
            BorderBrush = style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 12),
            Child = panel,
        };

        return new EditSurfaceSession(root, editor, baseline, EditSurfaceKind.Verbatim);
    }

    /// <summary>
    /// 为表格单元格创建编辑面。
    /// <para>
    /// 单元格内容是行内文本，排版与正文一致；只替换该格的内容元素，表格结构（网格、表头底色、对齐）不动。
    /// 与段落不同的是：这里会裁掉内容首尾的空白——那是源码里为对齐而写的填充空格
    /// （解析器不裁剪，预览因此也显示它们），不裁掉的话提交后会与源码里的空格叠加、越积越多。
    /// </para>
    /// </summary>
    public static EditSurfaceSession CreateForCell(TableCellData cell, PreviewStyle style, double viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(style);

        var baseline = new EditSurfaceBaseline(
            FontWeights.Normal,
            FontStyles.Normal,
            style.BodyFontSize,
            style.SansFamily,
            style.Text,
            Brushes.Transparent);

        var runs = EditInlineProjector.Project(cell.Inlines);
        TrimEdges(runs);

        var editor = CreateEditor(runs, style, baseline, viewportHeight, bottomMargin: 0d);
        return new EditSurfaceSession(editor, editor, baseline);
    }

    /// <summary>裁掉模型首尾的空白（只动最外层的文字段，不触碰令牌）。</summary>
    private static void TrimEdges(List<EditInline> runs)
    {
        while (runs.Count > 0 && runs[0] is { Kind: EditInlineKind.Text } head)
        {
            var trimmed = head.Text.TrimStart();
            if (trimmed.Length == head.Text.Length)
            {
                break;
            }

            runs.RemoveAt(0);
            if (trimmed.Length > 0)
            {
                runs.Insert(0, EditInline.NewText(
                    trimmed, head.Format, head.Foreground, head.Background, head.Size));
            }

            break;
        }

        while (runs.Count > 0 && runs[^1] is { Kind: EditInlineKind.Text } tail)
        {
            var trimmed = tail.Text.TrimEnd();
            if (trimmed.Length == tail.Text.Length)
            {
                break;
            }

            runs.RemoveAt(runs.Count - 1);
            if (trimmed.Length > 0)
            {
                runs.Add(EditInline.NewText(
                    trimmed, tail.Format, tail.Foreground, tail.Background, tail.Size));
            }

            break;
        }
    }

    /// <summary>按正文排版创建编辑面（段落与列表条目共用）。</summary>
    private static EditSurfaceSession CreateTextBlock(
        IReadOnlyList<PrtInline> inlines,
        PreviewStyle style,
        double viewportHeight,
        double bottomMargin)
    {
        var baseline = new EditSurfaceBaseline(
            FontWeights.Normal,
            FontStyles.Normal,
            style.BodyFontSize,
            style.SansFamily,
            style.Text,
            Brushes.Transparent);

        var runs = EditInlineProjector.Project(inlines);
        var editor = CreateEditor(runs, style, baseline, viewportHeight, bottomMargin);
        return new EditSurfaceSession(editor, editor, baseline);
    }

    private static EditSurfaceSession CreateHeading(
        HeadingBlock heading,
        PreviewStyle style,
        double viewportHeight)
    {
        var level = Math.Clamp(heading.Level, 1, style.HeadingSizes.Length);
        var baseline = new EditSurfaceBaseline(
            FontWeights.SemiBold,
            FontStyles.Normal,
            style.HeadingSize(level),
            style.SansFamily,
            style.Heading,
            Brushes.Transparent);

        var runs = EditInlineProjector.Project(heading.Inlines);
        var editor = CreateEditor(runs, style, baseline, viewportHeight, bottomMargin: 8d);
        var root = WrapHeadingChrome(editor, heading.AssignedNumber, level, style, baseline);
        return new EditSurfaceSession(root, editor, baseline);
    }

    /// <summary>
    /// 给标题编辑面套上「标题外观」：自动编号单独摆在左侧（不进入编辑内容，
    /// 因而不会被写回源码），一级标题另加底部细线——与预览的标题呈现保持一致。
    /// </summary>
    private static FrameworkElement WrapHeadingChrome(
        RichTextBox editor,
        string? assignedNumber,
        int level,
        PreviewStyle style,
        EditSurfaceBaseline baseline)
    {
        var grid = new Grid { Margin = new Thickness(0, 18, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (!string.IsNullOrEmpty(assignedNumber))
        {
            var number = new TextBlock
            {
                Text = assignedNumber,
                FontSize = baseline.FontSize,
                FontWeight = baseline.Weight,
                Foreground = style.SubtleText,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Top,
            };
            Grid.SetColumn(number, 0);
            grid.Children.Add(number);
        }

        editor.Margin = new Thickness(0);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);

        if (level > 1)
        {
            return grid;
        }

        return new Border
        {
            BorderBrush = style.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 6),
            Child = grid,
        };
    }

    /// <summary>创建并配置编辑控件。</summary>
    private static RichTextBox CreateEditor(
        IReadOnlyList<EditInline> runs,
        PreviewStyle style,
        EditSurfaceBaseline baseline,
        double viewportHeight,
        double bottomMargin)
    {
        var editor = new RichTextBox
        {
            Document = EditSurfaceBuilder.Build(runs, style, baseline, bottomMargin),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            AcceptsReturn = true,
            AcceptsTab = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FontFamily = baseline.Family,
            FontSize = baseline.FontSize,
            FontWeight = baseline.Weight,
            FontStyle = baseline.FontStyle,
            Foreground = baseline.Foreground,
            // 编辑面高度上限＝视口高度留出余量：长块在编辑态内部滚动，不把外框撑破。
            MaxHeight = Math.Max(200d, viewportHeight - 48d),
        };
        SpellCheck.SetIsEnabled(editor, false);
        // 编辑面必须自带**文本编辑**右键菜单（复制 / 粘贴 / 撤消…）。
        // 宿主预览（Preview）设了块级 ContextMenu；若编辑器自身为 null，WPF 右键解析会沿树
        // 向上用外层预览的块级菜单——用户渴望的「复制粘贴」就跑到了文档结构菜单上。
        editor.ContextMenu = BuildEditorContextMenu();

        // 回车 = 块内换行（需求 D-7）：不拆块。拆块仍走右键菜单的「插入框 / 插入段落」。
        editor.PreviewKeyDown += OnEditorPreviewKeyDown;

        // 只接受纯文本粘贴：图片 / 文件等非文本内容无法写回 PRT 源码，直接拦截以免产生不可序列化的内容。
        DataObject.AddPastingHandler(editor, OnPasting);

        return editor;
    }

    private static void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        if (sender is RichTextBox editor)
        {
            editor.CaretPosition.InsertLineBreak();
            e.Handled = true;
        }
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            e.CancelCommand();
        }
    }

    /// <summary>
    /// 标准文本编辑右键菜单。放在编辑器自己的 ContextMenu 上，覆盖宿主预览的块级菜单，
    /// 保证右键编辑器时拿到的是复制 / 粘贴等文本操作而非文档结构菜单。
    /// </summary>
    private static ContextMenu BuildEditorContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Undo });
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Redo });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Cut });
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Copy });
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Paste });
        return menu;
    }
}
