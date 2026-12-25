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
    /// <summary>
    /// 编辑面用例组的后半：表格 / 结构操作 / 插图 / 块属性 / 预览交互 / 空文档 / 视图模式 /
    /// 源码小窗 / 块级操作。拆出来只为让每个方法都在 D-06 的 60 行代码以内（行为一字未改）。
    /// </summary>
    private static async Task RunEditSurfaceStructureCasesAsync(CaseRunner runner)
    {
        await runner.CheckAsync("结构操作：表格插入 / 删除行", StructureTableRowAsync);
        await runner.CheckAsync("结构操作：表格插入 / 删除列（含对齐分隔行同步）", StructureTableColumnAsync);
        await runner.CheckAsync("结构操作：列表插入 / 删除条目", StructureListItemAsync);
        await runner.CheckAsync("结构操作：分栏插入 / 删除栏（含 cols 参数同步）", StructureLayoutColumnAsync);
        await runner.CheckAsync("结构操作：标签页插入 / 删除页签", StructureLayoutTabAsync);
        await runner.CheckAsync("插图编辑：题注就地编辑且图片语法 / id / 自动编号不受影响", FigureCaptionAsync);
        await runner.CheckAsync("插图编辑：图下说明段落独立写回（题注不牵连）", FigureDescriptionParagraphAsync);
        await runner.CheckAsync("插图编辑：无 caption= 参数时拒绝进入编辑态（安全兜底）", FigureWithoutCaptionRefusedAsync);
        await runner.CheckAsync("可视化编辑：编辑顶层章节标题 / 图题注时块体正文保留（不整块替换）", TopLevelNestedMountPreservesBodyAsync);
        await runner.CheckAsync("块属性：只改写目标参数，其余参数与块体逐字保留", BlockPropertyKeepsOthersAsync);
        await runner.CheckAsync("块属性：新增参数落在自由文本之前（否则写入不生效）", BlockPropertyInsertsBeforeFreeTextAsync);
        await runner.CheckAsync("块属性：布尔标志的写出与删除都不留残迹", BlockPropertyBooleanAsync);
        await runner.CheckAsync("块属性：标题落在自由文本上时就改写自由文本", BlockPropertyFreeTextTitleAsync);
        await runner.CheckAsync("块属性：含双引号的值被拒绝且源码一字不动", BlockPropertyRejectsQuoteAsync);
        await runner.CheckAsync("块属性：面板可开可关且不改动源码", BlockPropertyPanelToggleAsync);
        runner.Check("块属性：字段表随块类型而变", BlockPropertyCatalogFields);
        await runner.CheckAsync("预览交互：列表项吞掉 MouseLeftButtonDown（双击必须走隧道事件）", PreviewDoubleClickRoutingAsync);
        await runner.CheckAsync("预览交互：落点分派进入编辑，且可编辑块给出输入光标", PreviewEditAffordanceAsync);
        await runner.CheckAsync("预览交互：真实鼠标深度落点可进入编辑态", PreviewRealDepthHitAsync);
        await runner.CheckAsync("预览交互：可视化模式单击即进编辑（分栏模式不抢）", PreviewSingleClickEntersEditAsync);
        await runner.CheckAsync("可视化编辑：段末右箭头 / 段首左箭头跨块移动光标", CrossBlockCaretAsync);
        await runner.CheckAsync("块选区：Shift 连选多个段落后合并为一段（一次撤销）", MergeSelectedBlocksAsync);
        await runner.CheckAsync("源码面独立查找条：Ctrl+Shift+F 打开且不占文档查找条", SourceFindPanelAsync);
        await runner.CheckAsync("源码面独立查找：区分大小写、计数与首尾回绕", SourceFindNavigationAsync);
        await runner.CheckAsync("预览可视编辑：段落可就地改为标题 / 列表 / 引用 / 普通段", PreviewConvertBlockRoleAsync);
        await runner.CheckAsync("预览可视编辑：整块上下移动调整顺序", PreviewMoveBlockAsync);
        await runner.CheckAsync("空文档：预览占位可输入首段且提交后占位消失", EmptyDocumentFirstParagraphAsync);
        await runner.CheckAsync("空文档：空内容提交不写入源码（安全兜底）", EmptyDocumentBlankCommitRefusedAsync);
        await runner.CheckAsync("视图模式：可视化模式下单击 / 编辑预览不切成「分栏」且照常写回", PreviewOnlyStaysVisualAsync);
        await runner.CheckAsync("源码编辑：富文本编辑面不支持的块可就地改源码且不切模式", SourceEditAnyBlockAsync);
        await runner.CheckAsync("源码编辑：文档属性（文首 meta）可就地改", SourceEditMetaAsync);
        await runner.CheckAsync("源码编辑：整篇替换后一次撤销即回到原状", SourceEditWholeDocumentUndoAsync);
        await runner.CheckAsync("可视化编辑：把块包进容器（与源码栏「插入框」同一管线）", WrapBlockIntoSemanticAsync);
        await runner.CheckAsync("整块操作：提高 / 降低层级（缩进、反缩进，列表可嵌套）", BlockOpsIndentAsync);
        await runner.CheckAsync("整块操作：删除章节块连同其子树", BlockOpsDeleteSubtreeAsync);
        await runner.CheckAsync("整块操作：容器内插入段落落在容器内（不是容器外）", BlockOpsInsertInsideContainerAsync);
        await runner.CheckAsync("整块操作：转为分隔线（整块替换）", BlockOpsThematicBreakAsync);
    }

    private static async Task RunEditSurfaceCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.EditSurface))
        {
            return;
        }

        await runner.CheckAsync("可视化编辑：编辑面呈现渲染结果（非源码）", EditSurfaceShowsRenderedTextAsync);
        await runner.CheckAsync("可视化编辑：编辑面自带文本右键菜单（复制粘贴不落到外层块级菜单）", EditorHasTextContextMenuAsync);
        await runner.CheckAsync("可视化编辑：行内格式随编辑联动并写回为标记", EditSurfaceFormatInheritanceAsync);
        await runner.CheckAsync("可视化编辑：原子令牌在改动别处后原文保留", EditSurfaceTokenPreservationAsync);
        runner.Check("可视化编辑：写回自检拒绝无法安全表达的内容", MarkupWriterGuardsUnsafeContent);
        runner.Check("可视化编辑：转义往返稳定且可回读", MarkupWriterEscapingRoundTrip);
        runner.Check("行内顺序：文字在强调 / 链接之前不被挪位（缺陷回归）", InlineOrderPreserved);
        await runner.CheckAsync("可视化编辑：引用块内的段落可就地编辑且保留 `> ` 前缀", EditSurfaceQuoteChildAsync);
        await runner.CheckAsync("可视化编辑：列表条目文字可就地编辑且保留标记", EditSurfaceListItemAsync);
        await runner.CheckAsync("可视化编辑：跨行引用块可就地写回（逐行补回容器前缀）", EditSurfaceMultiLineQuoteAsync);
        await runner.CheckAsync("可视化编辑：顶层跨行段落可正常写回", EditSurfaceMultiLineParagraphAsync);
        await runner.CheckAsync("逐字编辑：代码块内容原样写回且围栏 / 语言保留", VerbatimCodeBlockAsync);
        await runner.CheckAsync("逐字编辑：公式块正文写回且 id / caption 保留", VerbatimEquationBlockAsync);
        await runner.CheckAsync("逐字编辑：正文含围栏行时改用另一种围栏写回（一次撤销回原）", VerbatimFenceConflictRefusedAsync);
        await runner.CheckAsync("逐字编辑：两种围栏标记都被占用时拒绝并说明", VerbatimFenceConflictUnavoidableAsync);
        await runner.CheckAsync("章节标题：title= 参数形式可就地编辑且属性保留", SectionTitleParameterAsync);
        await runner.CheckAsync("章节标题：块头自由文本形式可就地编辑", SectionTitleFreeTextAsync);
        await runner.CheckAsync("章节标题：来自块内标题行时拒绝写回（安全兜底）", SectionTitleFallbackRefusedAsync);
        await runner.CheckAsync("容器编辑：语义块（提示框）内的段落可就地编辑", ContainerSemanticAsync);
        await runner.CheckAsync("容器编辑：折叠块内的段落可就地编辑", ContainerCollapseAsync);
        await runner.CheckAsync("容器编辑：分栏块内的段落可就地编辑", ContainerColumnsAsync);
        await runner.CheckAsync("表格编辑：管道表单元格就地编辑且行列结构保留", TableCellPipeAsync);
        await runner.CheckAsync("表格编辑：完整表单元格就地编辑且题注保留", TableCellFencedAsync);
        await runner.CheckAsync("表格编辑：含合并单元格的表格拒绝单元格级编辑", TableCellMergeRefusedSync);
        await runner.CheckAsync("表格编辑：一处写回被拒后仍能继续改别的格子", TableCellEditContinuesAfterRefusalAsync);
        await runner.CheckAsync("表格编辑：Tab / Shift+Tab 提交本格并前后换格", TableCellTabNavigationAsync);
        await runner.CheckAsync("表格编辑：最后一格 Tab 自动补一行空行", TableCellTabAddsRowAsync);
        await RunEditSurfaceStructureCasesAsync(runner);

        // P1（文本层放宽）：行首守卫改为**上下文判定**——只对真会被块级解析成结构 / 注释的落点生效；
        // 表格单元格、列表项正文的第 1 行只走行内解析，那里的 `- ` / `//` 就是普通文字。
        runner.Check("文本层放宽：行首守卫按落点判定（块级拒绝 / 单元格与列表项放行）", MarkupWriterLineStartContext);
        await runner.CheckAsync("文本层放宽：列表项正文可写回行首标记（不再一律拒绝）", ListItemLineStartLiteralAsync);
        await runner.CheckAsync("文本层放宽：表格单元格可写回行首标记", TableCellLineStartLiteralAsync);
        await runner.CheckAsync("文本层放宽：单元格内的换行被拒绝且源码不动", TableCellNewlineRefusedAsync);
        await runner.CheckAsync("文本层放宽：列表条目的多行写法被挡住且源码不动", EditSurfaceListItemMultilineRefusedAsync);
        await runner.CheckAsync("文本层放宽：条目内有子块时正文改写被挡住", EditSurfaceListItemWithChildRefusedAsync);

        // P1（令牌 chip 化）：单击选中 / 双击改载荷 / 拖动换位置 / 整体删除。
        runner.Check("令牌 chip：载荷拆分与重建（往返 / 拒绝口径）", TokenPayloadRoundTrip);
        await runner.CheckAsync("令牌 chip：改载荷后就地生效并写回源码", TokenPayloadKbdAsync);
        await runner.CheckAsync("令牌 chip：引用 / 脚注 / 插图的载荷也能改，非法值被拒", TokenPayloadKindsAsync);
        await runner.CheckAsync("令牌 chip：拖动换顺序与整体删除都写回源码", TokenChipReorderAndDeleteAsync);

        // P1（文本层放宽·降级通道）：行首标记没有字面写法时，用行内代码保住原样并提示。
        runner.Check("文本层放宽：行首标记无法转义时降级为行内代码（文字不变 / 附说明）", MarkupWriterSoftenLineStart);
        await runner.CheckAsync("文本层放宽：段落以行首标记开头时走降级通道并提示", SoftenLineStartCommitAsync);
        await runner.CheckAsync("文本层放宽：标题正文按普通文字写回（不降级）且拒绝换行", HeadingLineStartLiteralAsync);
    }

    /// <summary>
    /// 编辑面必须自带文本编辑右键菜单，覆盖宿主预览的块级 ContextMenu，
    /// 否则右键编辑器得到的会是文档结构菜单（复制 / 粘贴跌落「外层」）。
    /// </summary>
    private static async Task<string> EditorHasTextContextMenuAsync()
    {
        var (view, window) = await CreateViewAsync("第一段。\n第二段。\n");
        try
        {
            var para = FirstBlock<ParagraphBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少段落块");

            if (!view.BeginInPlaceEdit(para))
            {
                throw new InvalidOperationException("未能进入段落编辑态");
            }

            var editor = view.InPlaceEditor
                ?? throw new InvalidOperationException("编辑面未挂载编辑器");
            var menu = editor.ContextMenu
                ?? throw new InvalidOperationException("编辑器缺少自己的右键菜单");

            var commands = menu.Items.OfType<MenuItem>()
                .Select(m => m.Command)
                .Where(c => c is not null)
                .ToHashSet();

            // 回归守护：编辑器不吃预览块级菜单，一定带「剪切 / 复制 / 粘贴」。
            if (!commands.Contains(ApplicationCommands.Cut)
                || !commands.Contains(ApplicationCommands.Copy)
                || !commands.Contains(ApplicationCommands.Paste))
            {
                throw new InvalidOperationException("编辑面右键菜单缺少剪切 / 复制 / 粘贴命令");
            }

            view.CancelInPlaceEdit();
            return "编辑面自带文本 ContextMenu（含剪切 / 复制 / 粘贴），不再落到外层预览块级菜单";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>预览「此块（可视编辑）」：段落可就地改写为标题 / 列表 / 引用，以及还原为普通段。</summary>
    private static async Task<string> PreviewConvertBlockRoleAsync()
    {
        var (view, window) = await CreateViewAsync("第一篇。\n\n第二篇。\n\n第三篇。\n");
        try
        {
            var first = FirstBlock<ParagraphBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少段落块");

            // 段落 → 二级标题。
            view.ApplyBlockKind(first, LineKind.Heading2);
            await view.ReparseAsync();
            view.UpdateLayout();
            var afterHeading = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!afterHeading.Contains("## 第一篇。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("段落应改写为「## 第一篇。」，实得：" + afterHeading);
            }

            // 标题 → 无序列表项。
            var heading = FirstBlock<HeadingBlock>(view)
                ?? throw new InvalidOperationException("应生成了标题块");
            view.ApplyBlockKind(heading, LineKind.Bullet);
            await view.ReparseAsync();
            view.UpdateLayout();
            var afterBullet = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!afterBullet.Contains("- 第一篇。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题应改写为「- 第一篇。」，实得：" + afterBullet);
            }

            // 列表项（在 ListBlock 容器内）→ 普通段落。
            var doc = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var list = doc.Root.Children.OfType<ListBlock>().FirstOrDefault()
                       ?? throw new InvalidOperationException("应生成了列表块");
            var bullet = list.Items.FirstOrDefault()
                ?? throw new InvalidOperationException("应生成了列表项");
            view.ApplyBlockKind(bullet, LineKind.Plain);
            await view.ReparseAsync();
            view.UpdateLayout();
            var afterRaw = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (afterRaw.Contains("- 第一篇。", StringComparison.Ordinal)
                || !afterRaw.Contains("第一篇。\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("列表项应还原为普通段落，实得：" + afterRaw);
            }

            return "段落 → 标题 → 列表项 → 普通段，预览内全程可就地改写且源码正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>预览「此块（可视编辑）」：在预览内整块上移 / 下移调整顺序。</summary>
    private static async Task<string> PreviewMoveBlockAsync()
    {
        var (view, window) = await CreateViewAsync("甲。\n\n乙。\n\n丙。\n");
        try
        {
            var first = FirstBlock<ParagraphBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少段落块");

            // 「甲。」下移一位（跳过空行）→ 排序变为 乙→甲→丙。
            view.ApplyBlockMove(first, +1);
            await view.ReparseAsync();
            view.UpdateLayout();
            var moved = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!moved.StartsWith("乙。\n\n甲。\n\n丙。\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("「甲。」应下移到「乙。」之后，实得：" + moved);
            }

            return "整块下移后顺序变为 乙→甲→丙，源码与顺序同步";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>空文档占位 → 输入首段 → 提交：源码生成首段、占位消失。全程普通段落，不套分栏。</summary>
    private static async Task<string> EmptyDocumentFirstParagraphAsync()
    {
        var (view, window) = await CreateViewAsync(string.Empty);
        try
        {
            var hint = FindEmptyHint(view)
                ?? throw new InvalidOperationException("空文档未显示可双击首段占位");

            if (!view.TryBeginEditAt(hint))
            {
                throw new InvalidOperationException("命中占位未能进入空文档编辑态");
            }

            if (!view.IsEmptyDocEditing || view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("应进入空文档编辑态而非普通块编辑态");
            }

            view.EmptyDocEditText = "这是第一段";
            view.CommitEmptyDocumentEdit();
            await view.ReparseAsync();
            view.UpdateLayout();

            if (!view.Text.Contains("这是第一段", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交后首段未写入源码：" + view.Text);
            }

            if (view.Text.Contains("::: columns", StringComparison.Ordinal)
                || view.Text.Contains("::: column", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("空文档首段不应套分栏：" + view.Text);
            }

            var paragraph = FirstBlock<ParagraphBlock>(view);
            if (paragraph is null || paragraph.Inlines.Count == 0)
            {
                throw new InvalidOperationException("提交后顶层未出现可编辑段落");
            }

            if (FindEmptyHint(view) is not null)
            {
                throw new InvalidOperationException("提交首段后占位应消失（文档已有内容）");
            }

            return "空文档占位进入编辑态 → 提交生成首段，占位消失";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>空文档：编辑面留空（纯空白）提交时不写入任何源码，仍保持空文档。</summary>
    private static async Task<string> EmptyDocumentBlankCommitRefusedAsync()
    {
        var (view, window) = await CreateViewAsync(string.Empty);
        try
        {
            var hint = FindEmptyHint(view);
            if (hint is null || !view.TryBeginEditAt(hint))
            {
                throw new InvalidOperationException("未能进入空文档编辑态");
            }

            view.EmptyDocEditText = "  \n  ";
            view.CommitEmptyDocumentEdit();
            await view.ReparseAsync();

            if (!string.IsNullOrWhiteSpace(view.Text))
            {
                throw new InvalidOperationException("空白内容本应被拒绝写入：" + view.Text);
            }

            if (FindEmptyHint(view) is null)
            {
                // 空文档占位项在虚拟化面板中按需实现：Reparse 已把占位项重新挂上模型，
                // 首屏 measure 后才真正实例化为可见元素，故显式量测一次再断言。
                view.UpdateLayout();
                view.Preview.UpdateLayout();
                if (FindEmptyHint(view) is null)
                {
                    throw new InvalidOperationException("拒绝写入后占位应保留，以便用户继续输入");
                }
            }

            return "空白内容不写入源码，占位保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 可视化模式（仅预览）下的编辑必须留在可视化模式：
    /// 单击预览块（双击进入编辑的第一下也走这条路径）不得把视图切成「分栏」，
    /// 且就地编辑提交后仍留在可视化模式——同时源码选区要跟着落点走，源码级操作才不会落错地方。
    /// </summary>
    /// <summary>
    /// 单击进入编辑：可视化模式下**单击**即进就地编辑；分栏模式与 Ctrl / Shift 点击都不抢编辑。
    /// <para>
    /// 单击这条路还背着"建立块选区 / 定位源码"和"按住拖动换位置"，三者不能互相踩。
    /// </para>
    /// </summary>
    private static async Task<string> PreviewSingleClickEntersEditAsync()
    {
        const string text = "第一段。\n\n第二段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var paragraphs = document.Root.Children.OfType<ParagraphBlock>().ToList();
            if (paragraphs.Count != 2)
            {
                throw new InvalidOperationException("测试文档应有 2 个段落，实得 " + paragraphs.Count);
            }

            // 分栏模式：源码栏可见，单击仍是"点一下就把源码光标挪到该块"，不抢编辑。
            view.ApplyViewMode(ViewMode.Split);
            view.UpdateLayout();
            var splitElement = FindPreviewElement(view, paragraphs[0])
                ?? throw new InvalidOperationException("未找到段落呈现元素");

            if (view.TryBeginEditOnSingleClick(splitElement))
            {
                throw new InvalidOperationException("分栏模式下单击不该进入就地编辑");
            }

            // 可视化模式：单击即进入编辑（落点取真实命中的最深子元素，与真实鼠标一致）。
            view.ApplyViewMode(ViewMode.PreviewOnly);
            // 列宽切换会触发一次重排；等这一帧排完再取元素，否则拿到的可能是上一轮的容器
            // （真实鼠标永远点在当前树上，不会点旧元素）。
            await Task.Delay(40);
            window.UpdateLayout();
            view.UpdateLayout();
            var element = FindPreviewElement(view, paragraphs[0])
                ?? throw new InvalidOperationException("未找到段落呈现元素");
            var deep = element.InputHitTest(new System.Windows.Point(3, 3)) as DependencyObject ?? element;

            if (!view.TryBeginEditOnSingleClick(deep))
            {
                throw new InvalidOperationException(
                    $"可视化模式下单击未能进入就地编辑（mode={view.Mode}，sourcePane={view.IsSourcePaneVisible}，"
                    + $"deep={deep.GetType().Name}，direct={view.TryBeginEditAt(deep)}，editing={view.IsInPlaceEditingForTest}）");
            }

            if (!view.IsEditingBlock(paragraphs[0]))
            {
                throw new InvalidOperationException("进入编辑的不是落点所在的段落");
            }

            view.CancelInPlaceEdit();
        }
        finally
        {
            window.Close();
        }

        return "可视化模式单击即进编辑；分栏模式单击仍只定位源码";
    }

    /// <summary>
    /// 单元格写回被拒后必须还能改别的格子。
    /// <para>
    /// 写回被拒时本工具有意留在编辑态（让用户就地改内容），但那个编辑态若把新落点一律挡掉，
    /// 用户就会"改完一格再也改不了别的格"，而且只有按 Esc 才出得来（提示里没这么说）。
    /// </para>
    /// </summary>
    private static async Task<string> TableCellEditContinuesAfterRefusalAsync()
    {
        const string text = "| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 100 |\n| Q2 | 200 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);

            if (!view.BeginCellEditAt(table, 1, 1))
            {
                throw new InvalidOperationException("未能进入 (1,1) 单元格编辑");
            }

            // 单元格内容按标准只能是单行：给多行 → 写回必被拒，且**刻意留在编辑态**。
            // 不重解析——写回被拒时源码没动，真实流程也不会触发重解析。
            view.InPlaceEditText = "1\n2";
            view.CommitInPlaceEdit();

            if (!view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("写回被拒时不该退出编辑态（用户还要就地改内容）");
            }

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("写回被拒却改了源码：" + Escape(view.Text));
            }

            // 换一格：必须进得去（原先在这里被"上一处还在编辑"挡掉，表现为点了没反应）。
            if (!view.BeginCellEditAt(table, 2, 1))
            {
                throw new InvalidOperationException("上一处写回被拒后，改别的单元格进不去（用户被锁死在编辑态）");
            }

            if (!string.Equals(view.InPlaceEditText, "200", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("新单元格的编辑面内容不对：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
        }
        finally
        {
            window.Close();
        }

        return "一处写回被拒后仍可继续编辑别的单元格（上一处按放弃处理，源码未改）";
    }

    /// <summary>Tab / Shift+Tab：提交本格后进入相邻格，源码逐格写回。</summary>
    private static async Task<string> TableCellTabNavigationAsync()
    {
        const string text = "| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 100 |\n| Q2 | 200 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 0))
            {
                throw new InvalidOperationException("未能进入 (1,0) 单元格编辑");
            }

            view.InPlaceEditText = "一季度";
            view.MoveToAdjacentCellForTest(backwards: false);

            if (!view.Text.Contains("| 一季度 | 100 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Tab 换格前未写回本格：" + Escape(view.Text));
            }

            if (view.EditingCellForTest != (1, 1))
            {
                throw new InvalidOperationException("Tab 后应停在 (1,1)，实际 " + view.EditingCellForTest);
            }

            view.InPlaceEditText = "一百";
            view.MoveToAdjacentCellForTest(backwards: true);

            if (!view.Text.Contains("| 一季度 | 一百 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Shift+Tab 换格前未写回本格：" + Escape(view.Text));
            }

            if (view.EditingCellForTest != (1, 0))
            {
                throw new InvalidOperationException("Shift+Tab 后应回到 (1,0)，实际 " + view.EditingCellForTest);
            }

            view.CancelInPlaceEdit();
        }
        finally
        {
            window.Close();
        }

        return "Tab 前进换格、Shift+Tab 后退换格，两格文字均写回";
    }

    /// <summary>最后一格 Tab：先写回本格，再补一行与全表等列数的空行（不进入半拆编辑态）。</summary>
    private static async Task<string> TableCellTabAddsRowAsync()
    {
        const string text = "| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 100 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 1))
            {
                throw new InvalidOperationException("未能进入 (1,1) 单元格编辑");
            }

            view.InPlaceEditText = "一百";
            var before = view.Text.Split('\n').Count(line => line.Contains('|', StringComparison.Ordinal));
            view.MoveToAdjacentCellForTest(backwards: false);
            var after = view.Text.Split('\n').Count(line => line.Contains('|', StringComparison.Ordinal));
            if (after != before + 1)
            {
                throw new InvalidOperationException($"最后一格 Tab 未补行：表格行数 {before} → {after}\n{view.Text}");
            }

            if (!view.Text.Contains("| 一百 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("补行前没有写回最后一格：" + Escape(view.Text));
            }

            if (view.EditingCellForTest is not null)
            {
                throw new InvalidOperationException("补行后应退出旧块的就地编辑（避免旧块引用失效）");
            }

            return $"补行前 {before} 行 → 补行后 {after} 行，末格文字已写回";
        }
        finally
        {
            window.Close();
        }
    }

}
