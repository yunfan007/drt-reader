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
    private readonly PreviewStyle _style;

    /// <summary>
    /// 行内渲染引擎：借用 <see cref="PreviewBuilder"/> 的行内实现（AppendInlines 已 internal 化），
    /// 只用其行内方法，不调用 Build（不会触碰它的锚点表）。
    /// </summary>
    private readonly PreviewBuilder _inlines;

    public VirtualPreviewBuilder(PreviewStyle style)
    {
        _style = style;
        _inlines = new PreviewBuilder(style);
    }

    /// <summary>文档所在目录，用于解析图片相对路径（透传给行内引擎）。</summary>
    public string? DocumentDirectory
    {
        get => _inlines.DocumentDirectory;
        set => _inlines.DocumentDirectory = value;
    }

    /// <summary>任务清单复选框被点击时的回调（与 <see cref="PreviewBuilder.TaskToggleCallback"/> 同义）。</summary>
    public Action<int, bool>? TaskToggleCallback { get; set; }

    /// <summary>
    /// 页签名（标签页头）被**双击**时的回调：宿主借此把页签头换成输入框就地改名
    /// （P4，§4.5 第 2 行）。参数是页签块与它的 <see cref="TabItem"/>。
    /// </summary>
    public Action<TabBlock, TabItem>? TabHeaderDoubleClickCallback { get; set; }

    /// <summary>
    /// 交叉引用 / 目录项被点击且目标块没有已实现元素时的回退导航
    /// （宿主把它接到「虚拟列表滚动到对应项」）。
    /// </summary>
    public Action<PrtBlock>? AnchorLinkFallback
    {
        get => _inlines.AnchorLinkFallback;
        set => _inlines.AnchorLinkFallback = value;
    }

    // ─────────────────────────────── 拆项（模型侧，一次性） ───────────────────────────────

    /// <summary>把整篇文档拆成虚拟列表项，并建立「可锚定块 → 项索引」映射。</summary>
    public VirtualPreviewModel BuildModel(PrtDocument document)
    {
        _inlines.Structure = document.Structure;
        var items = new List<object>();
        var blockToIndex = new Dictionary<PrtBlock, int>();

        AppendHeader(items, document.Metadata);

        foreach (var child in document.Root.Children)
        {
            // [[contents]] 独占段落升级为独立目录项（可点击跳转），其余按顶层块一项。
            if (child is ParagraphBlock { Inlines.Count: 1 } paragraph && paragraph.Inlines[0] is ContentsInline contents)
            {
                // 该段落本身也登记锚点（点击定位、光标联动对目录段落同样有效）。
                blockToIndex[child] = items.Count;
                items.Add(new TocItem(contents));
            }
            else
            {
                RegisterItemBlocks(blockToIndex, child, items.Count);
                items.Add(child);
            }
        }

        if (document.Structure.Footnotes.Count > 0)
        {
            items.Add(new FootnoteAreaItem(document));
        }

        // 空文档：没有任何列表项则进入不可命中的空白。注入「可双击首段」占位，
        // 让空白文档也能在预览里直接开始输入（占位项仅在确实没有任何内容时出现）。
        if (items.Count == 0)
        {
            items.Add(new EmptyDocumentHint());
        }

        return new VirtualPreviewModel(items, blockToIndex);
    }

    /// <summary>把一个块（含其全部后代）登记到所在列表项的索引上——锚点语义与 FlowDocument 版一致。</summary>
    private static void RegisterItemBlocks(Dictionary<PrtBlock, int> map, PrtBlock block, int index)
    {
        map[block] = index;
        foreach (var child in ChildrenOf(block))
        {
            RegisterItemBlocks(map, child, index);
        }
    }

    /// <summary>
    /// 枚举一个块的全部直接子块（锚点登记、降级文本提取与结构操作共用）。
    /// <para>internal 供 <c>DocumentView</c> 定位「某一栏属于哪个布局块」——源码树没有父指针，只能按树查。</para>
    /// </summary>
    internal static IEnumerable<PrtBlock> ChildrenOf(PrtBlock block) => block switch
    {
        QuoteBlock quote => quote.Children,
        SectionBlock section => section.Children,
        SummaryBlock summary => summary.Children,
        SemanticBlock semantic => semantic.Children,
        TextStyleBlock textStyle => textStyle.Children,
        AlignBlock align => align.Children,
        ListBlock list => list.Items,
        ListItemBlock item => item.Children,
        // 布局块的三类子块：分栏 / 标签页各自的内部块也要登记，否则其中的段落不可锚定、无法就地编辑。
        ColumnBlock column => column.Children,
        TabBlock tab => tab.Children,
        LayoutBlock layout => layout.Children
            .Cast<PrtBlock>()
            .Concat(layout.ColumnItems)
            .Concat(layout.TabItems),
        // 插图块：图下的说明段落属图块内容（图片语法段落由插图渲染代呈），
        // 不登记就无法锚定——点它只会命中外层图块，说明段落也就无法就地编辑。
        FigureBlock figure => figure.Children,
        _ => Enumerable.Empty<PrtBlock>(),
    };

    private static void AppendHeader(List<object> items, PrtMetadata metadata)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(metadata.Title);
        var hasSubtitle = !string.IsNullOrWhiteSpace(metadata.Subtitle);
        var metaLine = BuildMetaLine(metadata);
        if (hasTitle || hasSubtitle || metaLine.Length > 0)
        {
            items.Add(new HeaderItem(metadata));
        }
    }

    private static string BuildMetaLine(PrtMetadata metadata)
    {
        var parts = new List<string>();
        if (metadata.Authors.Count > 0)
        {
            parts.Add(string.Join("、", metadata.Authors));
        }
        if (!string.IsNullOrWhiteSpace(metadata.Date))
        {
            parts.Add(metadata.Date!);
        }
        if (!string.IsNullOrWhiteSpace(metadata.Version))
        {
            parts.Add("版本 " + metadata.Version);
        }
        if (metadata.Tags.Count > 0)
        {
            parts.Add("标签：" + string.Join(" / ", metadata.Tags));
        }
        return string.Join(" · ", parts);
    }

    // ─────────────────────────────── 渲染（元素侧，按需） ───────────────────────────────

    /// <summary>把一个列表项渲染为独立的 <see cref="FrameworkElement"/>（容器实现时调用）。</summary>
    public FrameworkElement RenderItem(object item) => item switch
    {
        HeaderItem header => RenderHeader(header.Metadata),
        TocItem toc => RenderToc(toc.Contents),
        FootnoteAreaItem footnotes => RenderFootnotes(footnotes.Document),
        EmptyDocumentHint => RenderEmptyHint(),
        PrtBlock block => RenderBlock(block),
        FrameworkElement element => element,
        _ => new TextBlock { Text = "（无法呈现的列表项）", Foreground = _style.MutedText },
    };

    /// <summary>空文档占位：次要色提示行，双击即在预览里输入首段（光标提示可编辑）。</summary>
    private FrameworkElement RenderEmptyHint()
    {
        var hint = new TextBlock
        {
            Text = "这是空白文档 —— 单击此处（可视化模式）或双击开始输入第一段",
            FontSize = _style.BodyFontSize,
            Foreground = _style.MutedText,
            Margin = new Thickness(0, 24, 0, 24),
            Cursor = System.Windows.Input.Cursors.IBeam,
            Tag = EmptyDocumentHint.HintTag,
        };
        return hint;
    }

    private FrameworkElement RenderHeader(PrtMetadata metadata)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        if (!string.IsNullOrWhiteSpace(metadata.Title))
        {
            panel.Children.Add(new TextBlock
            {
                Text = metadata.Title,
                FontSize = _style.HeadingSize(1) + 4,
                FontWeight = FontWeights.Bold,
                Foreground = _style.Heading,
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        if (!string.IsNullOrWhiteSpace(metadata.Subtitle))
        {
            panel.Children.Add(new TextBlock
            {
                Text = metadata.Subtitle,
                FontSize = _style.HeadingSize(3),
                Foreground = _style.SubtleText,
                Margin = new Thickness(0, 0, 0, 6),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        var metaLine = BuildMetaLine(metadata);
        if (metaLine.Length > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = metaLine,
                FontSize = 12.5,
                Foreground = _style.MutedText,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        return panel;
    }

    /// <summary>渲染一个块为 FE；单个块渲染异常就地降级，不拖垮整篇预览（与 FlowDocument 版同语义）。</summary>
    public FrameworkElement RenderBlock(PrtBlock block)
    {
        FrameworkElement element;
        try
        {
            element = RenderBlockCore(block);
        }
        catch (Exception ex)
        {
            element = DegradeCard("[渲染异常] " + block.GetType().Name, ex.Message);
        }

        // 记下「渲染元素 → 源块」：点击命中与就地编辑据此定位到**最内层**块，
        // 例如引用块里的某个段落、列表里的某一项，而不是只认得顶层的那一项。
        MarkEditableTarget(element, block);
        return element;
    }

    /// <summary>
    /// 给元素挂上「元素 → 源块」标记，并按该块能否就地编辑设置鼠标光标。
    /// <para>
    /// 光标是「这里可以改」的即时提示：可编辑块用输入光标（IBeam），其余保持箭头。
    /// 嵌套时更内层的元素生效（命中测试取最深元素），因此容器内的段落不会被外层容器的箭头盖住。
    /// </para>
    /// </summary>
    internal static void MarkEditableTarget(FrameworkElement element, PrtBlock block)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(block);

        element.Tag = block;
        element.Cursor = EditSurface.EditSurfaceFactory.CanEdit(block)
            ? System.Windows.Input.Cursors.IBeam
            : System.Windows.Input.Cursors.Arrow;
    }

    private FrameworkElement RenderBlockCore(PrtBlock block) => block switch
    {
        // meta / refs / theme 属于「元信息块」，本身不产生正文内容（与 FlowDocument 版一致不渲染）。
        MetaBlock or RefsBlock or ThemeBlock or DocumentStyleBlock => new Border { Height = 0, Margin = new Thickness(0) },
        ParagraphBlock paragraph => RenderParagraph(paragraph),
        HeadingBlock heading => RenderHeading(heading.Level, heading.AssignedNumber, heading.Inlines),
        ThematicBreakBlock => RenderDivider(),
        CodeBlock code => RenderCode(code.Code, code.Language),
        QuoteBlock quote => RenderQuote(quote),
        ListBlock list => RenderList(list),
        SectionBlock section => RenderSection(section),
        SemanticBlock semantic => RenderSemantic(semantic),
        SummaryBlock summary => RenderSummary(summary),
        LayoutBlock layout => RenderLayout(layout),
        TextStyleBlock textStyle => RenderTextStyle(textStyle),
        AlignBlock align => RenderAlign(align),
        PipeTableBlock pipe => RenderTable(pipe, pipe.Table, null, null),
        TableBlock table => RenderTable(table, table.Table, table.Caption, table.AssignedNumber),
        FigureBlock figure => RenderFigure(figure),
        // 组件块（15.8）优先按控件渲染；不在组件表里时（如计算未启用）退回降级卡片。
        ComputationBlock component when ComponentLookup?.Invoke(component) is { } found
            => RenderComponent(component, found),
        _ => RenderDegrade(block),
    };

    private FrameworkElement RenderParagraph(ParagraphBlock paragraph)
    {
        if (paragraph.Inlines.Count == 1 && paragraph.Inlines[0] is ContentsInline contents)
        {
            return RenderToc(contents);
        }
        var text = BlockText(paragraph.Inlines);
        text.Margin = new Thickness(0, 0, 0, 10);
        return text;
    }

    private FrameworkElement RenderHeading(int level, string? number, IReadOnlyList<PrtInline>? headingInlines, string? literalText = null)
    {
        var heading = new TextBlock
        {
            FontSize = _style.HeadingSize(level),
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.Heading,
            Margin = new Thickness(0, 18, 0, 8),
            TextWrapping = TextWrapping.Wrap,
        };
        if (!string.IsNullOrEmpty(number))
        {
            heading.Inlines.Add(new Run(number + " ") { Foreground = _style.SubtleText });
        }
        if (headingInlines is { Count: > 0 })
        {
            _inlines.AppendInlines(heading.Inlines, headingInlines);
        }
        else if (!string.IsNullOrEmpty(literalText))
        {
            heading.Inlines.Add(new Run(literalText));
        }

        if (level > 1)
        {
            return heading;
        }

        // 一级标题带底部细线（与 FlowDocument 版观感一致）。
        return new Border
        {
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 6),
            Child = heading,
        };
    }

    private FrameworkElement RenderDivider() => new Border
    {
        Height = 1,
        Background = _style.Border,
        Margin = new Thickness(0, 14, 0, 14),
    };

    private FrameworkElement RenderCode(string code, string? language)
    {
        var panel = new StackPanel();
        if (!string.IsNullOrWhiteSpace(language))
        {
            panel.Children.Add(new TextBlock
            {
                Text = language,
                FontFamily = _style.MonoFamily,
                FontSize = 11,
                Foreground = _style.MutedText,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        // 代码不折行，横向滚动查看（与常见阅读器一致；折行设置在 M2b 接管）。
        // 语法高亮用第三方库 AvalonEdit（vendor 于仓库 libs\AvalonEdit，离线编译），
        // 内置定义覆盖常见语言；未知语言退回纯文本（与旧行为逐字一致）。
        // 控件整体只读且不参与命中测试：预览的单击定位 / 双击编辑 / 块选区仍归外层管线。
        var editor = new ICSharpCode.AvalonEdit.TextEditor
        {
            IsReadOnly = true,
            IsHitTestVisible = false,
            Focusable = false,
            ShowLineNumbers = false,
            WordWrap = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FontFamily = _style.MonoFamily,
            FontSize = 13,
            Background = Brushes.Transparent,
            Foreground = _style.CodeText,
            Padding = new Thickness(0),
        };
        editor.Text = code;
        editor.SyntaxHighlighting = TryGetHighlightingDefinition(language);

        panel.Children.Add(editor);

        return new Border
        {
            Background = _style.CodeBackground,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 12),
            Child = panel,
        };
    }

    /// <summary>
    /// 把 PRT 代码块的语言标记映射到 AvalonEdit 内置高亮定义名（未知语言返回
    /// <see langword="null"/>，即纯文本渲染）。
    /// <para>
    /// 右边的名字必须与随程序分发的 <c>libs\AvalonEdit</c> 里**实际注册的定义名**逐字一致
    /// （即内置 xshd 的 <c>SyntaxDefinition/@name</c>）：名字写错时
    /// <see cref="HighlightingManager"/> 只返回 <see langword="null"/>，代码块会**静默**
    /// 退化成纯文本，界面上看不出任何错。例如 SQL 的定义名是 <c>TSQL</c>
    /// （xshd 的扩展名是 <c>.sql</c>），写成 <c>"SQL"</c> 就永远取不到定义。
    /// 自检用例「代码块高亮：语言别名归一且都能解析到内置定义」逐条对照这张表，
    /// 并逐个向 <see cref="HighlightingManager"/> 求证定义确实存在。
    /// </para>
    /// </summary>
    internal static string? TryGetHighlightingName(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        return language.Trim().ToLowerInvariant() switch
        {
            "c#" or "cs" or "csharp" => "C#",
            "c++" or "cpp" or "cxx" => "C++",
            "js" or "javascript" => "JavaScript",
            "ts" or "typescript" => "JavaScript",
            "py" or "python" => "Python",
            "html" or "htm" => "HTML",
            "xml" or "xaml" => "XML",
            // SQL 的内置定义名是 TSQL（xshd 名 = TSQL，扩展名 .sql）；写 "SQL" 会静默取不到。
            "sql" or "tsql" => "TSQL",
            "ps" or "ps1" or "powershell" => "PowerShell",
            "php" => "PHP",
            "java" => "Java",
            "css" => "CSS",
            "md" or "markdown" => "MarkDown",
            "tex" or "latex" => "TeX",
            "vb" or "vbnet" => "VB",
            _ => null,
        };
    }

    /// <summary>解析出高亮定义；未知语言或定义缺失时返回 <see langword="null"/>（纯文本）。</summary>
    private static IHighlightingDefinition? TryGetHighlightingDefinition(string? language)
    {
        var name = TryGetHighlightingName(language);
        return name is null ? null : HighlightingManager.Instance.GetDefinition(name);
    }

    private FrameworkElement RenderQuote(QuoteBlock quote)
    {
        var panel = new StackPanel();
        foreach (var child in quote.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return new Border
        {
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(14, 4, 0, 4),
            Margin = new Thickness(0, 4, 0, 12),
            Child = panel,
        };
    }

    private FrameworkElement RenderSection(SectionBlock section)
    {
        var level = Math.Clamp(section.NumberLevel, 1, 7);
        var panel = new StackPanel { Margin = new Thickness(level > 1 ? 14 : 0, 0, 0, 0) };

        var title = RenderHeading(level, section.AssignedNumber, null, section.Title ?? string.Empty);
        if (!string.IsNullOrEmpty(section.Title))
        {
            // 标题元素单独打标记，且与整个章节容器共用同一个源块：
            // 点击标题 → 命中最内层的标题元素（编辑标题）；点击章内段落 → 命中该段落。
            MarkEditableTarget(title, section);
        }

        // 无标题且未编号的章节不要渲染空的标题元素：它有大号字与 18px 上间距，
        // 会产生一段多余的空白间隔。
        if (section.Title?.Length > 0 || !string.IsNullOrEmpty(section.AssignedNumber))
        {
            panel.Children.Add(title);
        }
        foreach (var child in section.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return panel;
    }

    private FrameworkElement RenderList(ListBlock block)
    {
        var panel = new StackPanel { Margin = new Thickness(18, 0, 0, 10) };
        for (var i = 0; i < block.Items.Count; i++)
        {
            var item = block.Items[i];

            // 标记列 + 内容列：内容列要能按宽度折行，必须用 Grid 的星号列
            //（横向 StackPanel 会以无限宽测量子级，折行因此失效）。
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (item.IsTask)
            {
                // 任务清单（EXT）：真实复选框，点击经回调写回源文本（与 FlowDocument 版同语义）。
                var taskLine = item.Line;
                var checkBox = new CheckBox
                {
                    IsChecked = item.IsChecked,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 6, 0),
                };
                checkBox.Checked += (_, _) => TaskToggleCallback?.Invoke(taskLine, true);
                checkBox.Unchecked += (_, _) => TaskToggleCallback?.Invoke(taskLine, false);
                Grid.SetColumn(checkBox, 0);
                row.Children.Add(checkBox);
            }
            else
            {
                var marker = new TextBlock
                {
                    Text = block.Ordered ? (block.StartNumber + i) + ". " : "• ",
                    Foreground = _style.SubtleText,
                    Margin = new Thickness(0, 0, 2, 0),
                };
                Grid.SetColumn(marker, 0);
                row.Children.Add(marker);
            }

            var content = BlockText(item.Inlines);

            // 条目正文元素由 BlockText 直接构造（不经过 RenderBlock），这里补打「元素 → 源块」标记，
            // 否则项内就地编辑无法定位到「这一条」，只能退化成替换整个列表。
            MarkEditableTarget(content, item);

            Grid.SetColumn(content, 1);
            row.Children.Add(content);
            panel.Children.Add(row);

            foreach (var child in item.Children)
            {
                var nested = RenderBlock(child);
                nested.Margin = new Thickness(18, 0, 0, nested.Margin.Bottom);
                panel.Children.Add(nested);
            }
        }
        return panel;
    }

    /// <summary>
    /// 语义块（提示框）：底色 + 左侧粗边 + 「类型名：标题」，外观与 FlowDocument 版（打印/导出）一致。
    /// <para>子块经 <see cref="RenderBlock"/> 渲染，因此其中的段落天然获得就地编辑能力。</para>
    /// </summary>
    private FrameworkElement RenderSemantic(SemanticBlock semantic)
    {
        var accent = _style.CalloutBorder(semantic.Kind);
        var panel = new StackPanel();

        var title = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            Foreground = accent,
            Margin = new Thickness(0, 0, 0, 4),
            TextWrapping = TextWrapping.Wrap,
        };
        title.Inlines.Add(new Run(SemanticNaming.Label(semantic.Kind)));
        if (!string.IsNullOrWhiteSpace(semantic.Title))
        {
            title.Inlines.Add(new Run("：" + semantic.Title));
        }

        panel.Children.Add(title);
        foreach (var child in semantic.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return new Border
        {
            Background = _style.CalloutBackground(semantic.Kind),
            BorderBrush = accent,
            BorderThickness = new Thickness(4, 1, 1, 1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 14),
            Child = panel,
        };
    }

    /// <summary>摘要块：浅底卡片 + 斜体，外观与 FlowDocument 版一致。</summary>
    private FrameworkElement RenderSummary(SummaryBlock summary)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "摘要",
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.SubtleText,
            Margin = new Thickness(0, 0, 0, 6),
        });

        foreach (var child in summary.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return new Border
        {
            Background = _style.Surface,
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 14),
            Child = panel,
        };
    }

    /// <summary>布局块：分栏 / 折叠 / 标签页，外观与 FlowDocument 版一致。</summary>
    private FrameworkElement RenderLayout(LayoutBlock layout) => layout.Kind switch
    {
        LayoutKind.Columns => RenderColumns(layout),
        LayoutKind.Collapse => RenderCollapse(layout),
        LayoutKind.Tabs => RenderTabs(layout),
        _ => RenderDegrade(layout),
    };

    private FrameworkElement RenderColumns(LayoutBlock layout)
    {
        var items = layout.ColumnItems.Cast<PrtBlock>().ToList();
        var count = Math.Max(1, items.Count > 0 ? items.Count : layout.Columns);

        var grid = new Grid { Margin = new Thickness(0, 6, 0, 14) };
        for (var i = 0; i < count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (var i = 0; i < count; i++)
        {
            var host = new StackPanel();
            foreach (var child in BlocksOf(i < items.Count ? items[i] : null))
            {
                host.Children.Add(RenderBlock(child));
            }

            var column = new Border
            {
                BorderBrush = _style.Border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == count - 1 ? 0 : 4, 0),
                Child = host,
            };

            // 记录「渲染元素 → 栏块」：右键结构操作要能识别「这是第几栏」。
            // 注意不要用 i 越界访问：栏数可能回退到 layout.Columns。
            if (i < items.Count)
            {
                column.Tag = items[i];
            }

            Grid.SetColumn(column, i);
            grid.Children.Add(column);
        }

        return grid;
    }

    private FrameworkElement RenderCollapse(LayoutBlock layout)
    {
        var header = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(layout.Title) ? "折叠内容" : layout.Title,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.Text,
        };

        var host = new StackPanel();
        foreach (var child in layout.Children)
        {
            host.Children.Add(RenderBlock(child));
        }

        return new Expander
        {
            Header = header,
            IsExpanded = layout.DefaultOpen,
            Content = host,
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 10, 6),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 6, 0, 14),
        };
    }

    private FrameworkElement RenderTabs(LayoutBlock layout)
    {
        var tabControl = new TabControl
        {
            Background = _style.PageBackground,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 6, 0, 14),
        };

        foreach (var tab in layout.TabItems)
        {
            var host = new StackPanel();
            foreach (var child in tab.Children)
            {
                host.Children.Add(RenderBlock(child));
            }

            var headerText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(tab.Name) ? "标签" : tab.Name,
                ToolTip = "双击改名",
                VerticalAlignment = VerticalAlignment.Center,
            };

            var tabItem = new TabItem
            {
                Header = headerText,
                Content = host,
            };

            // P4（§4.5 第 2 行）：页签名**就地双击改名**——只认页签头那一条的双击，
            // 双击页签正文（内容区）不算（那里属于正文编辑）。
            if (TabHeaderDoubleClickCallback is { } onRename)
            {
                headerText.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2)
                    {
                        onRename(tab, tabItem);
                        e.Handled = true;
                    }
                };
            }

            // 记录「标签页 → 页签块」：右键结构操作要能识别「这是哪个页签」。
            tabItem.Tag = tab;
            tabControl.Items.Add(tabItem);
        }

        return tabControl;
    }

    /// <summary>样式块（`::: text`）：把颜色 / 字号 / 对齐 / 粗斜体 / 删除线下沉到内部的文本元素。</summary>
    private FrameworkElement RenderTextStyle(TextStyleBlock textStyle)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        foreach (var child in textStyle.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        if (textStyle.Color is { } color)
        {
            ApplyToTextBlocks(panel, text => text.Foreground = PreviewStyle.NamedBrush(color));
        }

        if (textStyle.Size is { } size)
        {
            ApplyToTextBlocks(panel, text => text.FontSize = ColorPalette.FontSizePixel(size));
        }

        if (textStyle.Align is { } alignment)
        {
            ApplyToTextBlocks(panel, text => text.TextAlignment = ToWpfAlignment(alignment));
        }

        if (textStyle.Bold)
        {
            ApplyToTextBlocks(panel, text => text.FontWeight = FontWeights.Bold);
        }

        if (textStyle.Italic)
        {
            ApplyToTextBlocks(panel, text => text.FontStyle = FontStyles.Italic);
        }

        if (textStyle.Strike)
        {
            ApplyToTextBlocks(panel, text => text.TextDecorations = TextDecorations.Strikethrough);
        }

        return panel;
    }

    private FrameworkElement RenderAlign(AlignBlock align)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        foreach (var child in align.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        ApplyToTextBlocks(panel, text => text.TextAlignment = ToWpfAlignment(align.Align));
        return panel;
    }

    /// <summary>把一段设置下沉到子树里的全部文本元素（块级样式在虚拟预览中的等价手段）。</summary>
    private static void ApplyToTextBlocks(DependencyObject root, Action<TextBlock> apply)
    {
        if (root is TextBlock textBlock)
        {
            apply(textBlock);
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            ApplyToTextBlocks(VisualTreeHelper.GetChild(root, i), apply);
        }
    }

    /// <summary>取分栏 / 标签页子块的内部块；普通块即其自身。</summary>
    private static IEnumerable<PrtBlock> BlocksOf(PrtBlock? block) => block switch
    {
        ColumnBlock column => column.Children,
        TabBlock tab => tab.Children,
        null => Enumerable.Empty<PrtBlock>(),
        _ => new[] { block },
    };

    private static WpfTextAlignment ToWpfAlignment(PrtTextAlignment alignment) => alignment switch
    {
        PrtTextAlignment.Center => WpfTextAlignment.Center,
        PrtTextAlignment.Right => WpfTextAlignment.Right,
        PrtTextAlignment.Justify => WpfTextAlignment.Justify,
        _ => WpfTextAlignment.Left,
    };

    /// <summary>M2a 降级卡片：类型标签 + 纯文本（内容不丢，样式化渲染在 M2b 补齐）。</summary>
    private FrameworkElement RenderDegrade(PrtBlock block)
    {
        var (label, body) = Describe(block);
        return DegradeCard(label, body);
    }

    private FrameworkElement DegradeCard(string label, string body)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.MutedText,
            Margin = new Thickness(0, 0, 0, 3),
        });
        if (!string.IsNullOrWhiteSpace(body))
        {
            panel.Children.Add(new TextBlock
            {
                Text = body,
                FontSize = _style.BodyFontSize - 1,
                Foreground = _style.SubtleText,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        return new Border
        {
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 12),
            Child = panel,
        };
    }

    /// <summary>
    /// 预览内目录明细的「全部展开」条目上限（与侧边栏大纲 <c>MainWindow.OutlineExpandAllLimit</c> 同一策略）：
    /// 条目不超过该值时直接展开明细；超过则默认收起为一行占位，点击展开——
    /// 实测 3001 条明细一次全量构建 + 布局 ≈ 2 秒 UI 停顿（首屏的主要停顿源），收起后打开大文档即零停顿。
    /// </summary>
    internal const int TocExpandAllLimit = 300;

    private FrameworkElement RenderToc(ContentsInline contents)
    {
        var entries = FilterToc(contents.Depth, contents.Mode);
        var panel = new StackPanel { Margin = new Thickness(12, 0, 0, 14) };
        if (entries.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "（目录：当前无已编号章节）",
                FontStyle = FontStyles.Italic,
                Foreground = _style.MutedText,
            });
            return panel;
        }

        // 小目录：直接展开明细（观感与 FlowDocument 版一致）。
        if (entries.Count <= TocExpandAllLimit)
        {
            foreach (var line in BuildTocEntryLines(entries))
            {
                panel.Children.Add(line);
            }

            return panel;
        }

        // 大目录：默认收起为一行占位，首次点击才构建明细（方案原文允许「展开为目录明细或保持占位」）。
        var summary = new TextBlock
        {
            Text = "目录（" + entries.Count + " 条，点击展开）",
            Foreground = _style.SubtleText,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent,   // 让整行（而非仅文字字形）可点
        };
        var holder = new ContentControl();
        var expanded = false;
        summary.MouseLeftButtonUp += (_, e) =>
        {
            if (expanded)
            {
                return;
            }

            expanded = true;
            var detail = new StackPanel();
            foreach (var line in BuildTocEntryLines(entries))
            {
                detail.Children.Add(line);
            }

            holder.Content = detail;
            summary.Text = "目录（" + entries.Count + " 条）";
            e.Handled = true;
        };
        panel.Children.Add(summary);
        panel.Children.Add(holder);
        return panel;
    }

    /// <summary>把目录条目构建为带缩进的可点击明细行（点击经 <see cref="AnchorLinkFallback"/> 滚动到目标块）。</summary>
    private IEnumerable<TextBlock> BuildTocEntryLines(List<TocEntry> entries)
    {
        foreach (var entry in entries)
        {
            var line = new TextBlock
            {
                Margin = new Thickness(Math.Max(0, entry.Level - 1) * 18, 1, 0, 1),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var text = string.IsNullOrWhiteSpace(entry.Number)
                ? entry.Title
                : entry.Number + " " + entry.Title;
            var link = new Hyperlink(new Run(text))
            {
                Foreground = _style.SubtleText,
                TextDecorations = null,
            };
            if (entry.Source is { } target)
            {
                var captured = target;
                link.Click += (_, e) =>
                {
                    AnchorLinkFallback?.Invoke(captured);
                    e.Handled = true;
                };
            }

            line.Inlines.Add(link);
            yield return line;
        }
    }

    private FrameworkElement RenderFootnotes(PrtDocument document)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 20, 0, 10) };
        panel.Children.Add(new Border { Height = 1, Background = _style.Border, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock
        {
            Text = "脚注",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.SubtleText,
            Margin = new Thickness(0, 0, 0, 6),
        });
        foreach (var footnote in document.Structure.Footnotes)
        {
            panel.Children.Add(new TextBlock
            {
                Text = footnote.Number + ". " + footnote.Content,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }
        return panel;
    }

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

