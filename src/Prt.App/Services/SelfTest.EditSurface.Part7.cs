using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

// 可视化编辑（WYSIWYG）专项用例（SelfTest 的 partial）。
//
// 用例考的是「所见即所得」的四条硬约束：
//   1. 编辑面呈现的是**渲染结果**，不是源码（标记符号不出现在编辑面里）；
//   2. 行内格式随编辑联动（在加粗段内写入的字符，提交后仍在 `**…**` 之内）；
//   3. 原子令牌（键盘按键 / 脚注 / 交叉引用）在改动别处后**原文逐字保留**；
//   4. 写回前必须自检：无法安全表达的内容一律拒绝写回，绝不把内容改写成别的结构。
internal static partial class SelfTest
{
    /// 构造一个挂在屏幕外窗口里的视图（虚拟化面板按视口实例化项，必须有真实布局）。
    /// <para>解析必须用 await 而非阻塞等待：<c>ReparseAsync</c> 的续体要回到 UI 线程，
    /// 阻塞 UI 线程会直接死锁。</para>
    /// </summary>
    private static async Task<(DocumentView View, Window Window)> CreateViewAsync(string text)
    {
        var view = new DocumentView(new DocumentTab { Text = text, UntitledIndex = 1 });
        view.ConfigureDefaults(null, null);
        view.LoadText(text);

        var window = new Window
        {
            Content = view,
            Width = 900,
            Height = 600,
            Left = -3000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();

        await view.ReparseAsync();
        await Task.Delay(80);   // 排空挂载后的首帧布局
        view.UpdateLayout();
        return (view, window);
    }

    /// <summary>插图题注：题注是块头 `caption=` 的参数值，就地编辑只替换该值本身。</summary>
    private static async Task<string> FigureCaptionAsync()
    {
        const string text = "# 标题\n\n::: figure id=\"fig-overview\" caption=\"系统总体结构\"\n![示意图](a.png)\n\n上图展示了系统的分层结构。\n::: end figure\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var figure = FirstBlock<FigureBlock>(view);
            if (!view.BeginInPlaceEdit(figure))
            {
                throw new InvalidOperationException("未能进入插图题注的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "系统总体结构", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本应为题注本身（不含「图N: 」前缀）：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "系统总体结构（改）";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("caption=\"系统总体结构（改）\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("题注未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"fig-overview\"", StringComparison.Ordinal)
                || !view.Text.Contains("![示意图](a.png)", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("图片语法或 id 被改动：" + view.Text);
            }

            if (view.Text.Contains("图1", StringComparison.Ordinal))
            {
                // 自动编号由渲染按块序分配，不属于 `caption=` 的值；写进源码会在下次渲染时叠加。
                throw new InvalidOperationException("自动编号被写进了源码：" + view.Text);
            }

            return "仅 `caption` 参数值被替换；图片语法、`id` 与自动编号均未受影响";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>插图题注的编辑不影响图下的说明段落——后者是独立子块，按段落就地编辑。</summary>
    private static async Task<string> FigureDescriptionParagraphAsync()
    {
        const string text = "# 标题\n\n::: figure id=\"fig-overview\" caption=\"系统总体结构\"\n![示意图](a.png)\n\n上图展示了系统的分层结构。\n::: end figure\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var figure = FirstBlock<FigureBlock>(view);
            // 图块内有两类段落：承载图片语法的（由插图渲染代呈、不单独渲染）与说明段落。
            // 要取后者——前者在预览里没有呈现元素，本就不可就地编辑。
            var paragraph = figure.Children
                                .OfType<ParagraphBlock>()
                                .FirstOrDefault(p => !PreviewBuilder.IsImageOnlyParagraph(p))
                            ?? throw new InvalidOperationException("插图块内缺少说明段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入图下说明段落的编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "上图展示了系统的分层结构。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "改写后的说明。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("改写后的说明。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("说明段落未写回：" + view.Text);
            }

            if (!view.Text.Contains("caption=\"系统总体结构\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("题注被牵连改动：" + view.Text);
            }

            return "说明段落独立写回，题注与图片语法不受影响";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>插图没有 `caption=` 参数：预览中定位不到可改写的文字，必须拒绝进入编辑态。</summary>
    private static async Task<string> FigureWithoutCaptionRefusedAsync()
    {
        const string text = "# 标题\n\n::: figure id=\"fig-plain\"\n![示意图](a.png)\n::: end figure\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var figure = FirstBlock<FigureBlock>(view);
            if (view.BeginInPlaceEdit(figure))
            {
                throw new InvalidOperationException("无题注的插图本应拒绝进入可视化编辑态");
            }

            if (view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("拒绝后不应处于编辑态");
            }

            return "无 `caption=` 参数的插图被拒绝（提示改源码），未进入编辑态";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 回归守护：顶层区块 / 插图的挂载点（章节标题、图题注）是项内的**子元素**，
    /// 编辑它们时只能替换那一个元素，绝不能让整块（正文 / 图片）在编辑态消失。
    /// <para>
    /// 历史缺陷：整项判定只看「块所在容器 == 项容器」，对顶层块恒成立，导致编辑
    /// 章节标题 / 图题注时把整个块的渲染内容换成标题编辑框，正文与图片瞬间消失。
    /// </para>
    /// </summary>
    private static async Task<string> TopLevelNestedMountPreservesBodyAsync()
    {
        const string text = "# 标题\n\n"
            + "::: section id=\"sec-x\" title=\"设计要点\"\n章内正文。\n::: end section\n\n"
            + "::: figure id=\"fig-y\" caption=\"总体结构\"\n![示意图](a.png)\n\n图片下方说明。\n::: end figure\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少章节块");
            var sectionBody = section.Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("章节块内缺少正文段落");

            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            // 编辑标题期间，章节正文的渲染元素必须仍存在（证明未被整块替换成标题编辑框）。
            if (FindPreviewElement(view, sectionBody) is null)
            {
                throw new InvalidOperationException("编辑章节标题时正文从预览中消失（整块被误替换）");
            }

            view.CancelInPlaceEdit();
            await view.ReparseAsync();

            var figure = FirstBlock<FigureBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少插图块");
            var figureBody = figure.Children
                                 .OfType<ParagraphBlock>()
                                 .FirstOrDefault(p => !PreviewBuilder.IsImageOnlyParagraph(p))
                ?? throw new InvalidOperationException("插图块内缺少说明段落");

            if (!view.BeginInPlaceEdit(figure))
            {
                throw new InvalidOperationException("未能进入插图题注的可视化编辑态");
            }

            if (FindPreviewElement(view, figureBody) is null)
            {
                throw new InvalidOperationException("插图题注编辑期间说明段落 / 图片区域从预览中消失（整块被误替换）");
            }

            view.CancelInPlaceEdit();
            return "编辑章节标题 / 图题注期间，块体正文与说明段落的渲染元素仍然保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块属性：只改写目标参数，其余参数（含裸标志）与块体逐字保留。</summary>
    private static async Task<string> BlockPropertyKeepsOthersAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-a\" title=\"设计要点\" numeration=\"mixed\" toc\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            if (!view.ApplyBlockPropertiesForTest(section, new[] { new HeaderUpdate("numeration", "arabic") }))
            {
                throw new InvalidOperationException("块头改写未能写回：" + (status ?? "（无提示）"));
            }

            await view.ReparseAsync();

            if (!view.Text.Contains("numeration=\"arabic\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编号样式未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"sec-a\"", StringComparison.Ordinal)
                || !view.Text.Contains("title=\"设计要点\"", StringComparison.Ordinal)
                || !view.Text.Contains(" toc", StringComparison.Ordinal)
                || !view.Text.Contains("章内正文。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其余参数或块体被改动：" + view.Text);
            }

            return "仅 `numeration` 被替换；`id` / `title` / 裸标志 `toc` 与块体逐字保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 块属性：新增参数必须落在**自由文本之前**——解析器遇到非法名（中文标题）即把余下全部
    /// 当作自由文本并停止解析，追加到行尾的参数会被吞掉，表现为「属性写了却不生效」。
    /// </summary>
    private static async Task<string> BlockPropertyInsertsBeforeFreeTextAsync()
    {
        const string text = "# 标题\n\n::: section 我的标题\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            if (!view.ApplyBlockPropertiesForTest(section, new[] { new HeaderUpdate("id", "sec-b") }))
            {
                throw new InvalidOperationException("块头改写未能写回：" + (status ?? "（无提示）"));
            }

            await view.ReparseAsync();

            if (!view.Text.Contains("::: section id=\"sec-b\" 我的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("新增参数未落在自由文本之前：" + view.Text.Replace("\n", "⏎", StringComparison.Ordinal));
            }

            var reparsed = FirstBlock<SectionBlock>(view);
            if (!string.Equals(reparsed.Id, "sec-b", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("重新解析后的 id 不符：" + reparsed.Id);
            }

            if (!string.Equals(reparsed.Title, "我的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("重新解析后的标题不符：" + reparsed.Title);
            }

            return "新增参数插在自由文本之前，重新解析后 id 与标题都正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块属性：布尔字段勾上写出裸标志、去掉则整段删除。</summary>
    private static async Task<string> BlockPropertyBooleanAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-c\" toc=\"false\"\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.ApplyBlockPropertiesForTest(section, new[] { new HeaderUpdate("toc", "true", AsBareFlag: true) }))
            {
                throw new InvalidOperationException("布尔标志未能写出");
            }

            await view.ReparseAsync();

            if (!view.Text.Contains("::: section id=\"sec-c\" toc", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("裸标志未写出或与前一参数黏连：" + view.Text);
            }

            if (view.Text.Contains("toc=\"false\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("旧的值参数未被替换：" + view.Text);
            }

            if (!FirstBlock<SectionBlock>(view).IncludeInToc)
            {
                throw new InvalidOperationException("重新解析后「列入目录」未生效");
            }

            var reparsed = FirstBlock<SectionBlock>(view);
            if (!view.ApplyBlockPropertiesForTest(reparsed, new[] { new HeaderUpdate("toc", null, AsBareFlag: true) }))
            {
                throw new InvalidOperationException("布尔标志未能删除");
            }

            await view.ReparseAsync();

            if (view.Text.Contains("toc", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标志删除后仍有残留：" + view.Text);
            }

            return "勾上写出裸标志、去掉整段删除，且重新解析结果与界面一致";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块属性：标题落在自由文本上时就改写自由文本（解析器以自由文本优先于 `title=`）。</summary>
    private static async Task<string> BlockPropertyFreeTextTitleAsync()
    {
        const string text = "# 标题\n\n::: note 提示标题\n提示内容。\n::: end note\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var semantic = FirstBlock<SemanticBlock>(view);
            var titleField = BlockPropertyCatalog
                .Describe(semantic, hasTitleParameter: false, hasFreeText: true)
                .FirstOrDefault(field => string.Equals(field.Name, "title", StringComparison.Ordinal));

            if (titleField is null || titleField.Target != PropertyFieldTarget.FreeText)
            {
                throw new InvalidOperationException("已有自由文本标题时，字段落点应判为自由文本");
            }

            if (!view.ApplyBlockPropertiesForTest(semantic, Array.Empty<HeaderUpdate>(), "改写后的提示标题"))
            {
                throw new InvalidOperationException("自由文本标题未能写回");
            }

            await view.ReparseAsync();

            if (!view.Text.Contains("::: note 改写后的提示标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("自由文本标题未写回：" + view.Text);
            }

            var reparsed = FirstBlock<SemanticBlock>(view);
            if (!string.Equals(reparsed.Title, "改写后的提示标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("重新解析后的标题不符：" + reparsed.Title);
            }

            return "自由文本标题就地改写，重新解析结果一致";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块属性：含英文双引号的值在块头无法表达（解析器不支持转义引号），必须拒绝且源码不动。</summary>
    private static async Task<string> BlockPropertyRejectsQuoteAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-d\"\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var section = FirstBlock<SectionBlock>(view);

            if (view.ApplyBlockPropertiesForTest(section, new[] { new HeaderUpdate("title", "含\"引号\"的标题") }))
            {
                throw new InvalidOperationException("含双引号的值本应被拒绝");
            }

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝后源码不应有任何改动：" + view.Text);
            }

            return "含英文双引号的值被拒绝（块头无法表达），源码一字未动";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>块属性：面板可打开 / 关闭且不改动源码；没有块头参数的块被拒绝。</summary>
    private static async Task<string> BlockPropertyPanelToggleAsync()
    {
        const string text = "# 标题\n\n一段正文。\n\n::: section id=\"sec-e\" title=\"设计要点\"\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var section = FirstBlock<SectionBlock>(view);

            if (!view.ShowBlockProperties(section) || !view.IsPropertyPanelOpen)
            {
                throw new InvalidOperationException("属性面板未能打开");
            }

            view.CloseBlockProperties();
            if (view.IsPropertyPanelOpen)
            {
                throw new InvalidOperationException("属性面板未能关闭");
            }

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("打开 / 关闭面板不应改动源码：" + view.Text);
            }

            if (view.ShowBlockProperties(FirstParagraph(view)))
            {
                throw new InvalidOperationException("段落没有块头参数，本应拒绝打开属性面板");
            }

            return "面板可开可关且不改源码；无块头属性的块被拒绝并提示";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 预览的双击要能到得了宿主：`ListBoxItem` 会在冒泡阶段把 MouseLeftButtonDown 标记为已处理
    /// （它用这次点击完成选中），于是 ListBox 级的 `MouseDoubleClick` **永远不会被派发**
    /// ——这正是「双击没反应」的根因，故订阅改走**隧道**事件。
    /// <para>本用例守护这个前提：一旦列表项不再吞事件，就该回头复核双击的订阅方式。</para>
    /// </summary>
    private static async Task<string> PreviewDoubleClickRoutingAsync()
    {
        const string text = "# 标题\n\n一段正文。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            if (view.Preview.ItemContainerGenerator.ContainerFromIndex(0) is not ListBoxItem container)
            {
                throw new InvalidOperationException("首项容器未生成，无法验证事件路由");
            }

            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            };
            container.RaiseEvent(args);

            if (!args.Handled)
            {
                throw new InvalidOperationException(
                    "列表项没有吞掉 MouseLeftButtonDown；本仓库据此判定「冒泡的 MouseDoubleClick 不可达」，"
                    + "若此前提已变，需复核 DocumentView 里双击事件的订阅方式");
            }

            return "列表项确实先吞掉 MouseLeftButtonDown，故双击只能走隧道事件";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 落点分派（双击事件与自检共用 `TryBeginEditAt`）与「此处可编辑」的光标提示。
    /// </summary>
}
