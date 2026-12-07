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

    private static async Task<string> PreviewOnlyStaysVisualAsync()
    {
        const string text = "第一段。\n\n第二段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var paragraphs = document.Root.Children.OfType<ParagraphBlock>().ToList();
            if (paragraphs.Count != 2)
            {
                throw new InvalidOperationException("测试文档应有 2 个段落，实得 " + paragraphs.Count);
            }

            // 单击路径：定位源码不得换视图模式（原先在这里被切成「分栏」）。
            view.JumpEditorToBlockForTest(paragraphs[1]);
            if (view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("单击预览把视图模式改成了 " + view.Mode);
            }

            // 选区仍要跟着落点走：右键「插入框 / 块属性」等源码级操作以它为基准。
            if (!view.Editor.SelectedText.Contains("第二段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("可视化模式下单击未把源码选区移到该块所在行：『" + view.Editor.SelectedText + "』");
            }

            // 双击进入编辑 → 提交：全程留在可视化模式，写回照常生效。
            if (!view.BeginInPlaceEdit(paragraphs[0]))
            {
                throw new InvalidOperationException("可视化模式下未能进入就地编辑态");
            }

            view.InPlaceEditText = "改过的第一段。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();

            if (view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("提交就地编辑后视图模式变成了 " + view.Mode);
            }

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!after.Contains("改过的第一段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("可视化模式下的就地编辑未写回源码：" + after);
            }

            return "单击只挪选区、不换模式；就地编辑提交后仍在可视化模式，写回正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 源码编辑（逃生口）：表格块这类**富文本编辑面不支持的块**，也必须能在预览里就地改源码——
    /// 否则"可视化模式的编辑能力 == 源码栏"就不成立（用户仍得切到分栏去改表格结构 / 合并单元格 /
    /// 表头与对齐行）。本用例考三件事：进得去、写回正确、全程不切视图模式。
    /// </summary>
    private static async Task<string> SourceEditAnyBlockAsync()
    {
        const string text = "# 标题\n\n| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 100 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var table = FirstBlock<PipeTableBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少管道表块");

            if (view.BeginInPlaceEdit(table))
            {
                throw new InvalidOperationException("富文本编辑面本不该支持表格块（若已支持，请同步本用例的立意）");
            }

            if (!view.BeginBlockSourceEdit(table))
            {
                throw new InvalidOperationException("未能进入表格块的源码编辑态");
            }

            if (!view.IsSourceEditing || view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("源码编辑应就地进入且不改变视图模式，实得 " + view.Mode);
            }

            // 改一格内容（同时验证：块源码编辑拿到的是**整块源码**，含表头与对齐分隔行）。
            if (!view.SourceEditText.Contains("| :--- | ---: |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块源码编辑应包含整块源码（表头 / 对齐行），实得：" + view.SourceEditText);
            }

            view.SourceEditText = "| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 999 |";
            view.CommitSourceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();

            if (view.IsSourceEditing)
            {
                throw new InvalidOperationException("提交后应退出源码编辑态");
            }

            if (view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("源码编辑提交把视图模式改成了 " + view.Mode);
            }

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!after.Contains("| Q1 | 999 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("表格块的源码编辑未写回：" + after);
            }

            if (!after.Contains("# 标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块源码编辑不应牵连其它块：" + after);
            }

            return "表格块（富文本编辑面不支持）可就地改整段源码；写回正确、其它块不受影响、全程留在可视化模式";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>源码编辑：文首 `::: meta`（文档属性）必须能在预览里就地改，不必切到分栏。</summary>
    private static async Task<string> SourceEditMetaAsync()
    {
        const string text = "::: meta\ntitle: 原题\nlang: zh-CN\n::: end meta\n\n第一段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            if (!view.BeginHeadSourceEdit())
            {
                throw new InvalidOperationException("未能进入文档属性（文首 meta）的源码编辑态");
            }

            if (!view.SourceEditText.Contains("title: 原题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("文档属性源码不符：" + view.SourceEditText);
            }

            view.SourceEditText = "::: meta\ntitle: 新题\nlang: zh-CN\n::: end meta";
            view.CommitSourceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!after.Contains("title: 新题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("文档属性未写回：" + after);
            }

            if (!after.Contains("第一段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("改文档属性不应牵连正文：" + after);
            }

            if (view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("改文档属性把视图模式改成了 " + view.Mode);
            }

            return "文首 meta 可就地改（标题写到 title、正文不受影响），仍留在可视化模式";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 源码编辑：整篇源码替换后，**一次撤销**即回到原状——证明它与源码栏共用同一条撤销栈
    /// （可视化模式下的编辑因此和源码栏一样可撤销）。
    /// </summary>
    private static async Task<string> SourceEditWholeDocumentUndoAsync()
    {
        const string text = "甲。\n\n乙。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            var before = view.Text;

            if (!view.BeginWholeDocumentSourceEdit())
            {
                throw new InvalidOperationException("未能进入整篇源码编辑态");
            }

            view.SourceEditText = "丙。\n\n丁。\n";
            view.CommitSourceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!after.StartsWith("丙。", StringComparison.Ordinal) || !after.Contains("丁。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("整篇源码替换未写回：" + after);
            }

            if (view.Mode != ViewMode.PreviewOnly)
            {
                throw new InvalidOperationException("整篇源码编辑把视图模式改成了 " + view.Mode);
            }

            view.Undo();      // 一次撤销（与源码栏同一条栈）
            await view.ReparseAsync();
            view.UpdateLayout();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("整篇源码编辑应一次撤销即回到原状，实得：" + view.Text);
            }

            return "整篇源码可就地替换，一次撤销即回到原状（与源码栏共用撤销栈）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 把块包进容器（语义框）：可视化模式的「包裹此块进…」与源码栏的「插入框」是同一条管线，
    /// 因此源码栏能做的包裹，预览里也能做——这是"结构创建"这一面的对等。
    /// </summary>
    private static async Task<string> WrapBlockIntoSemanticAsync()
    {
        const string text = "甲。\n\n乙。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var first = FirstBlock<ParagraphBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少段落块");

            if (!view.WrapBlockInSnippet(first, "sem.note"))
            {
                throw new InvalidOperationException("未能把该块包进语义框");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!after.Contains("::: note", StringComparison.Ordinal)
                || !after.Contains("::: end note", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("包裹后未生成语义框围栏：" + after);
            }

            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (!document.Root.Children.OfType<SemanticBlock>().Any())
            {
                throw new InvalidOperationException("包裹后应出现语义块：" + after);
            }

            if (document.Root.Children.OfType<ParagraphBlock>().Count() != 1
                || !after.Contains("乙。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("包裹只应影响目标块，其余块须留在容器外：" + after);
            }

            return "段落被包进 `::: note`：围栏生成、内容保留、另一块留在容器外";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 整块缩进 / 反缩进：与源码栏里"选中整块手工缩进"等价——列表条目由此成为嵌套子项，
    /// 反缩进再把它提回顶层。考的是区间口径（整块每一行）与可逆性。
    /// </summary>
    private static async Task<string> BlockOpsIndentAsync()
    {
        const string text = "- 甲\n- 乙\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var list = view.Document?.Root.Children.OfType<ListBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("测试文档缺少列表块");
            var second = list.Items[1];

            if (!view.IndentBlock(second, deeper: true))
            {
                throw new InvalidOperationException("提高层级失败");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            var deeper = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!deeper.Contains("  - 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("缩进后应成为嵌套条目（两个前导空格）：" + deeper);
            }

            // 反缩进用同一个块对象：缩进只改文本，该块的行号与结束行号未变。
            if (!view.IndentBlock(second, deeper: false))
            {
                throw new InvalidOperationException("降低层级失败");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            var shallow = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (shallow.Contains("  - 乙", StringComparison.Ordinal)
                || !shallow.Contains("- 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("反缩进应回到顶层：\n" + shallow);
            }

            return "整块缩进 / 反缩进可逆，条目层级随之嵌套与还原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 删除整块：范围必须由块自己的 <c>EndLine</c> 决定，章节 / 容器要**连同子树**一并删除。
    /// （旧实现取"下一个锚点行首"，删章节只会删掉标题行，把里面的内容留在原地。）
    /// </summary>
    private static async Task<string> BlockOpsDeleteSubtreeAsync()
    {
        const string text = "::: section title=\"甲\"\n### 小节\n正文。\n::: end section\n\n后面一段。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var section = FirstBlock<SectionBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少章节块");

            if (!view.DeleteBlock(section))
            {
                throw new InvalidOperationException("删除章节块失败");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            var after = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (after.Contains("小节", StringComparison.Ordinal) || after.Contains("正文。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删除章节块应连同子树一并删除，实得：\n" + after);
            }

            if (!after.Contains("后面一段。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删除章节块不应牵连后面的块：\n" + after);
            }

            return "章节块连同子树被整段删除，后续块保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 容器内插入段落：落点取**本块内容末尾**而不是"下一个块的行首"，新段落必须落在容器内
    /// （语义块内部的段落数 +1），否则用户会发现"在提示框里插一段"其实插到了框外。
    /// </summary>
    private static async Task<string> BlockOpsInsertInsideContainerAsync()
    {
        const string text = "::: note\n第一段。\n::: end note\n\n乙。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var note = document.Root.Children.OfType<SemanticBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("测试文档缺少语义块");
            var inner = note.Children.OfType<ParagraphBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("语义块内缺少段落");

            if (!view.InsertAfterBlock(inner, "新段落", "测试插入"))
            {
                throw new InvalidOperationException("容器内插入段落失败");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            note = document.Root.Children.OfType<SemanticBlock>().FirstOrDefault()
                ?? throw new InvalidOperationException("语义块丢失：" + view.Text);
            var inside = note.Children.OfType<ParagraphBlock>().Count();
            if (inside != 2)
            {
                throw new InvalidOperationException(
                    "新段落应落在容器内（容器内段落数应为 2，实得 " + inside + "）：\n" + view.Text);
            }

            return "在提示框内的段落之后插入：新段落落在容器内，容器结构保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>整块转为分隔线：整块被替换为 `---`，其它块不受影响。</summary>
    private static async Task<string> BlockOpsThematicBreakAsync()
    {
        const string text = "甲。\n\n乙。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            view.ApplyViewMode(ViewMode.PreviewOnly);
            view.UpdateLayout();

            var first = FirstBlock<ParagraphBlock>(view)
                ?? throw new InvalidOperationException("测试文档缺少段落块");

            if (!view.ConvertBlockToThematicBreak(first))
            {
                throw new InvalidOperationException("转为分隔线失败");
            }

            await view.ReparseAsync();
            view.UpdateLayout();

            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (!document.Root.Children.OfType<ThematicBreakBlock>().Any())
            {
                throw new InvalidOperationException("应生成分隔线块：\n" + view.Text);
            }

            if (!view.Text.Contains("乙。", StringComparison.Ordinal)
                || view.Text.Contains("甲。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("只应替换目标块：\n" + view.Text);
            }

            return "目标段落整块替换为 `---`，另一段不受影响";
        }
        finally
        {
            window.Close();
        }
    }

    private static FrameworkElement? FindEmptyHint(DocumentView view)
        => DocumentView.FindTaggedElement(view.Preview, static t => ReferenceEquals(t, Prt.App.Rendering.EmptyDocumentHint.HintTag));

    /// <summary>
    /// 诊断（临时）：真实鼠标双击的原始落点是渲染元素内**最深**的命中点（如文本内部的 Run），
    /// 而非最外层的元素本身。这里用 <see cref="InputHitTest"/> 取深度命中点作为落点，
    /// 验证它经 `TryBeginEditAt` 向上定位块并进入编辑态——若此失败即复现"双击进不了编辑框"。
    /// </summary>
    private static async Task<string> PreviewRealDepthHitAsync()
    {
        const string text = "# 标题\n\n一段正文内容。\n\n- 列表项A\n- 列表项B\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            var element = FindPreviewElement(view, paragraph)
                ?? throw new InvalidOperationException("未找到段落呈现元素");

            // 诊断：段落不应被任何分栏/布局容器错误包裹。沿视觉树收集祖先的块标记——
            // 若普通正文的祖先里出现 ColumnBlock / LayoutBlock，即证实在「分栏」容器内，是回归。
            var ancestors = string.Join(
                ",",
                WalkAncestorsOfType(element)
                    .Select(t => t.GetType().Name));

            if (WalkAncestorsOfType(element).Any(t => t is ColumnBlock or TabBlock or LayoutBlock))
            {
                throw new InvalidOperationException(
                    "普通段落竟被分栏/布局容器包裹（回归）：" + ancestors);
            }

            // 真实鼠标命中最深子元素；若命中不落在子级就退回元素本身。
            var deep = element.InputHitTest(new System.Windows.Point(3, 3)) as DependencyObject ?? element;
            view.UpdateLayout();

            if (!view.TryBeginEditAt(deep))
            {
                throw new InvalidOperationException(
                    "深度落点未能进入编辑：deep=" + (deep is null ? "null" : deep.GetType().Name)
                    + " 元素标签=" + element.Tag);
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("进入编辑的不是落点所在的段落");
            }

            view.CancelInPlaceEdit();

            // 列表条目：也验证内层落点。
            await view.ReparseAsync();
            view.UpdateLayout();
            var list = FirstBlock<ListBlock>(view);
            var itemElement = FindPreviewElement(view, list.Items[0])
                ?? throw new InvalidOperationException("未找到列表项呈现元素");
            var deepItem = itemElement.InputHitTest(new System.Windows.Point(3, 3)) as DependencyObject ?? itemElement;
            view.UpdateLayout();
            if (!view.TryBeginEditAt(deepItem))
            {
                throw new InvalidOperationException("列表项深度落点未能进入编辑：deep=" + deepItem.GetType().Name);
            }

            view.CancelInPlaceEdit();
            await view.ReparseAsync();
            return "段落与列表项的深度命中落点均能进入编辑态";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>分栏：插入一栏 / 删除一栏，`cols=` 参数同步。</summary>
    private static async Task<string> StructureLayoutColumnAsync()
    {
        const string text = "# 标题\n\n::: columns cols=2\n::: column\n左栏文字。\n::: end column\n::: column\n右栏文字。\n::: end column\n::: end columns\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            if (layout.ColumnItems.Count != 2)
            {
                throw new InvalidOperationException("初始栏数不符：" + layout.ColumnItems.Count);
            }

            view.RunStructureOperationForTest(
                layout.ColumnItems[0], -1, -1, DocumentView.StructureOperation.InsertLayoutColumnRight);
            await view.ReparseAsync();

            var afterInsert = FirstBlock<LayoutBlock>(view);
            if (afterInsert.ColumnItems.Count != 3)
            {
                throw new InvalidOperationException("插入栏后栏数不符：" + afterInsert.ColumnItems.Count);
            }

            if (!view.Text.Contains("cols=3", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块头 cols 参数未同步：" + view.Text);
            }

            if (!view.Text.Contains("新栏", StringComparison.Ordinal)
                || !view.Text.Contains("左栏文字。", StringComparison.Ordinal)
                || !view.Text.Contains("右栏文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("栏内容异常：" + view.Text);
            }

            // 删除刚插入的那一栏（序号 1）。
            view.RunStructureOperationForTest(
                afterInsert.ColumnItems[1], -1, -1, DocumentView.StructureOperation.DeleteLayoutColumn);
            await view.ReparseAsync();

            var afterDelete = FirstBlock<LayoutBlock>(view);
            if (afterDelete.ColumnItems.Count != 2)
            {
                throw new InvalidOperationException("删除栏后栏数不符：" + afterDelete.ColumnItems.Count);
            }

            if (!view.Text.Contains("cols=2", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删除后 cols 参数未同步：" + view.Text);
            }

            if (view.Text.Contains("新栏", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("栏未被删除：" + view.Text);
            }

            return "插入栏 → 3 栏（cols=3），删除栏 → 2 栏（cols=2），原有栏保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>标签页：插入一个页签 / 删除一个页签。</summary>
    private static async Task<string> StructureLayoutTabAsync()
    {
        const string text = "# 标题\n\n::: tabs\n::: tab name=\"方案 A\"\n方案 A 的说明。\n::: end tab\n::: tab name=\"方案 B\"\n方案 B 的说明。\n::: end tab\n::: end tabs\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            if (layout.TabItems.Count != 2)
            {
                throw new InvalidOperationException("初始页签数不符：" + layout.TabItems.Count);
            }

            view.RunStructureOperationForTest(
                layout.TabItems[0], -1, -1, DocumentView.StructureOperation.InsertTabAfter);
            await view.ReparseAsync();

            var afterInsert = FirstBlock<LayoutBlock>(view);
            if (afterInsert.TabItems.Count != 3)
            {
                throw new InvalidOperationException("插入页签后数量不符：" + afterInsert.TabItems.Count);
            }

            if (!view.Text.Contains("name=\"方案 A\"", StringComparison.Ordinal)
                || !view.Text.Contains("name=\"方案 B\"", StringComparison.Ordinal)
                || !view.Text.Contains("name=\"新标签\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("页签名称异常：" + view.Text);
            }

            // 删除刚插入的那个页签（序号 1）。
            view.RunStructureOperationForTest(
                afterInsert.TabItems[1], -1, -1, DocumentView.StructureOperation.DeleteTab);
            await view.ReparseAsync();

            var afterDelete = FirstBlock<LayoutBlock>(view);
            if (afterDelete.TabItems.Count != 2)
            {
                throw new InvalidOperationException("删除页签后数量不符：" + afterDelete.TabItems.Count);
            }

            if (view.Text.Contains("新标签", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("页签未被删除：" + view.Text);
            }

            if (!view.Text.Contains("::: end tabs", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("布局围栏被破坏：" + view.Text);
            }

            return "插入页签 → 3 个，删除页签 → 2 个，名称与围栏保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>表格行：在目标行下方插入一行、再删除该行，其余行不受影响。</summary>
    private static async Task<string> StructureTableRowAsync()
    {
        const string text = "# 标题\n\n| A | B |\n| :-: | :-: |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);

            view.RunStructureOperationForTest(table, 1, 0, DocumentView.StructureOperation.InsertRowBelow);
            await view.ReparseAsync();

            var afterInsert = FirstBlock<PipeTableBlock>(view).Table;
            if (afterInsert.BodyRows.Count != 2)
            {
                throw new InvalidOperationException("插入行后表体行数不符：" + afterInsert.BodyRows.Count);
            }

            if (!view.Text.Contains("|  |  |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("新行未按预期生成：" + view.Text);
            }

            if (!view.Text.Contains("| 1 | 2 |", StringComparison.Ordinal)
                || !view.Text.Contains("| A | B |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("原有行列被改动：" + view.Text);
            }

            // 删除刚插入的末行（展平后序号为 2）。
            var reparsed = FirstBlock<PipeTableBlock>(view);
            view.RunStructureOperationForTest(reparsed, 2, 0, DocumentView.StructureOperation.DeleteRow);
            await view.ReparseAsync();

            var afterDelete = FirstBlock<PipeTableBlock>(view).Table;
            if (afterDelete.BodyRows.Count != 1)
            {
                throw new InvalidOperationException("删除行后表体行数不符：" + afterDelete.BodyRows.Count);
            }

            return "插入行 → 2 行，删除行 → 1 行，表头与既有数据行保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>表格列：在右侧插入一列、再删除该列；每一行与对齐分隔行都必须同步。</summary>
    private static async Task<string> StructureTableColumnAsync()
    {
        const string text = "# 标题\n\n| A | B |\n| :-: | :-: |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);

            view.RunStructureOperationForTest(table, 0, 0, DocumentView.StructureOperation.InsertColumnRight);
            await view.ReparseAsync();

            var afterInsert = FirstBlock<PipeTableBlock>(view).Table;
            if (afterInsert.ColumnCount != 3
                || afterInsert.HeaderRows[0].Cells.Count != 3
                || afterInsert.BodyRows[0].Cells.Count != 3)
            {
                throw new InvalidOperationException("插入列后列数不符：" + afterInsert.ColumnCount);
            }

            // 对齐分隔行必须同步新增一格（否则整张表会错列）。
            if (!view.Text.Contains("| :-- |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("对齐分隔行未同步：" + view.Text);
            }

            if (!view.Text.Contains("| A |  | B |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("表头未按预期插列：" + view.Text);
            }

            // 删除刚插入的那一列（序号 1）。
            var reparsed = FirstBlock<PipeTableBlock>(view);
            view.RunStructureOperationForTest(reparsed, 0, 1, DocumentView.StructureOperation.DeleteColumn);
            await view.ReparseAsync();

            var afterDelete = FirstBlock<PipeTableBlock>(view).Table;
            if (afterDelete.ColumnCount != 2 || afterDelete.BodyRows[0].Cells.Count != 2)
            {
                throw new InvalidOperationException("删除列后列数不符：" + afterDelete.ColumnCount);
            }

            if (!view.Text.Contains("| A | B |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删除列后原内容不符：" + view.Text);
            }

            return "插入列 → 3 列（分隔行同步），删除列 → 2 列，原单元格内容保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>列表条目：在下方插入一条、再删一条，其余条目不动。</summary>
    private static async Task<string> StructureListItemAsync()
    {
        const string text = "# 标题\n\n- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var list = FirstBlock<ListBlock>(view);
            var first = list.Items[0];

            view.RunStructureOperationForTest(first, -1, -1, DocumentView.StructureOperation.InsertItemBelow);
            await view.ReparseAsync();

            var afterInsert = FirstBlock<ListBlock>(view);
            if (afterInsert.Items.Count != 3)
            {
                throw new InvalidOperationException("插入条目后条目数不符：" + afterInsert.Items.Count);
            }

            if (!view.Text.Contains("- 新条目", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("新条目未按预期生成：" + view.Text);
            }

            // 删除新插入的中间条目（序号 1）。
            view.RunStructureOperationForTest(afterInsert.Items[1], -1, -1, DocumentView.StructureOperation.DeleteItem);
            await view.ReparseAsync();

            var afterDelete = FirstBlock<ListBlock>(view);
            if (afterDelete.Items.Count != 2)
            {
                throw new InvalidOperationException("删除条目后条目数不符：" + afterDelete.Items.Count);
            }

            if (view.Text.Contains("新条目", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("条目未被删除：" + view.Text);
            }

            if (!view.Text.Contains("- 第一项", StringComparison.Ordinal)
                || !view.Text.Contains("- 第二项", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其余条目被误改：" + view.Text);
            }

            return "插入条目 → 3 条，删除条目 → 2 条，标记与其余条目保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>管道表：单元格就地编辑，只改该格文本，行列与其它格不动。</summary>
    private static async Task<string> TableCellPipeAsync()
    {
        const string text = "# 标题\n\n| 季度 | 收入 |\n| :--- | ---: |\n| Q1 | 100 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);

            // 展平后：0 = 表头行，1 = 首个表体行；分隔行不进入行数据。
            if (!view.BeginCellEditAt(table, 1, 1))
            {
                throw new InvalidOperationException("未能进入管道表单元格编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "100", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格内容不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "150";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("| Q1 | 150 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格未写回：" + view.Text);
            }

            if (!view.Text.Contains("| 季度 | 收入 |", StringComparison.Ordinal)
                || !view.Text.Contains("| :--- | ---: |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("表头或分隔行被破坏：" + view.Text);
            }

            return "单元格「100 → 150」写回正确，表头与分隔行保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>完整表（`::: table`）：单元格就地编辑，题注与围栏保留。</summary>
    private static async Task<string> TableCellFencedAsync()
    {
        const string text = "# 标题\n\n::: table id=\"t1\" caption=\"计划\"\n| 阶段 | 负责 |\n| :-- | :-- |\n| 需求 | 产品部 |\n::: end table\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<TableBlock>(view);

            if (!view.BeginCellEditAt(table, 1, 1))
            {
                throw new InvalidOperationException("未能进入完整表单元格编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "产品部", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格内容不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "产品组";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("| 需求 | 产品组 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格未写回：" + view.Text);
            }

            if (!view.Text.Contains("caption=\"计划\"", StringComparison.Ordinal)
                || !view.Text.Contains("::: end table", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("题注或围栏被破坏：" + view.Text);
            }

            return "完整表单元格写回正确，`caption` 与围栏保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 含合并标记（`++` / `^^` / 跨行列）的表格：模型单元格数与源码分段数不再一致，
    /// 单元格级定位必然错位——必须拒绝，且不改动任何内容。
    /// </summary>
    private static async Task<string> TableCellMergeRefusedSync()
    {
        const string text = "# 标题\n\n::: table id=\"t2\"\n| 甲 | 乙 | ++ |\n| :-- | :-: | :-: |\n| 一 | 二 | 三 |\n::: end table\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<TableBlock>(view);
            if (view.BeginCellEditAt(table, 1, 1))
            {
                throw new InvalidOperationException("含合并单元格的表格本应拒绝单元格级编辑");
            }

            if (view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("拒绝后不应处于编辑态");
            }

            return "含合并单元格的表格被拒绝单元格级编辑（提示改源码），未进入编辑态";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>语义块（提示框）：真实渲染为带底色的卡片，其内部段落可原地编辑，卡片结构保留。</summary>
    private static async Task<string> ContainerSemanticAsync()
    {
        const string text = "# 标题\n\n::: note\n提示内容。\n::: end note\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var semantic = FirstBlock<SemanticBlock>(view);
            var paragraph = semantic.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("语义块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入语义块内段落的编辑态（可能仍是降级卡片渲染）");
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("命中的不是语义块内的段落");
            }

            if (!string.Equals(view.InPlaceEditText, "提示内容。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "提示内容已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("提示内容已改。", StringComparison.Ordinal)
                || !view.Text.Contains("::: note", StringComparison.Ordinal)
                || !view.Text.Contains("::: end note", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("语义块内容或围栏异常：" + view.Text);
            }

            return "语义块内段落就地编辑成功，提示框围栏保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>折叠块（默认展开）：内部段落可原地编辑，折叠块围栏与标题参数保留。</summary>
    private static async Task<string> ContainerCollapseAsync()
    {
        const string text = "# 标题\n\n::: collapse title=\"补充说明\" default-open=true\n折叠内的段落。\n::: end collapse\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            var paragraph = layout.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("折叠块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入折叠块内段落的编辑态（可能未默认展开）");
            }

            view.InPlaceEditText = "折叠内已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("折叠内已改。", StringComparison.Ordinal)
                || !view.Text.Contains("default-open=true", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("折叠块内容或块头参数异常：" + view.Text);
            }

            return "折叠块内段落就地编辑成功，`default-open` 参数保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>分栏块：栏内段落可原地编辑（栏结构由嵌套 ColumnBlock 承载）。</summary>
    private static async Task<string> ContainerColumnsAsync()
    {
        const string text = "# 标题\n\n::: columns cols=2\n::: column\n左栏文字。\n::: end column\n::: column\n右栏文字。\n::: end column\n::: end columns\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            var column = layout.ColumnItems.FirstOrDefault()
                         ?? throw new InvalidOperationException("分栏块缺少栏");
            var paragraph = column.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("栏内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入栏内段落的编辑态（分栏子块可能未登记锚点）");
            }

            if (!string.Equals(view.InPlaceEditText, "左栏文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "左栏已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("左栏已改。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("栏内段落未写回：" + view.Text);
            }

            if (!view.Text.Contains("右栏文字。", StringComparison.Ordinal)
                || !view.Text.Contains("::: end columns", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其它栏或分栏结构被破坏：" + view.Text);
            }

            return "栏内段落就地编辑成功，另一栏与分栏结构保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>章节标题取自 `title="…"` 参数：只替换参数值，`id` 等其余属性不动。</summary>
    private static async Task<string> SectionTitleParameterAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-design\" title=\"设计要点\"\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "设计要点", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "设计要点（改）";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("title=\"设计要点（改）\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题参数未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"sec-design\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其余属性被改动：" + view.Text);
            }

            return "仅 `title` 参数值被替换，`id` 与块体保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>章节标题取自块头自由文本（`::: section 我的标题`）：替换类型名之后的文本。</summary>
    private static async Task<string> SectionTitleFreeTextAsync()
    {
        const string text = "# 标题\n\n::: section 我的标题\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "我的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "改写后的标题";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("::: section 改写后的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("自由文本标题未写回：" + view.Text);
            }

            return "块头自由文本标题写回正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>标题来自块内标题行：预览中定位不到来源，必须拒绝写回、源码不动。</summary>
    private static async Task<string> SectionTitleFallbackRefusedAsync()
    {
        const string text = "# 标题\n\n::: section\n# 章标题\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            view.InPlaceEditText = "不该生效的标题";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (view.Text.Contains("不该生效的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块内标题行来源本应拒绝写回，实际却写入了：" + view.Text);
            }

            if (!view.Text.Contains("# 章标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝写回时源码被改动：" + view.Text);
            }

            view.CancelInPlaceEdit();
            return "块内标题行来源被拒绝写回，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 代码块：内容按**逐字**写回——代码里的 `*` 不得被当成行内标记转义，
    /// 围栏与语言标记必须原样保留。
    /// </summary>
    private static async Task<string> VerbatimCodeBlockAsync()
    {
        const string text = "# 标题\n\n```js\nconst a = 1;\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "const a = 1;", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "const b = 2 * 3;\nreturn b * b;";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("const b = 2 * 3;", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码内容未写回：" + view.Text);
            }

            if (view.Text.Contains("\\*", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码内容被当成行内标记转义了：" + view.Text);
            }

            if (!view.Text.Contains("```js", StringComparison.Ordinal)
                || !view.Text.Contains("\n```\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏或语言标记被破坏：" + view.Text);
            }

            return "代码原样写回（`*` 未被转义），围栏与 `js` 语言标记保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>公式块：正文写回，块头参数（id / caption）与结束围栏不受影响。</summary>
    private static async Task<string> VerbatimEquationBlockAsync()
    {
        const string text = "# 标题\n\n::: equation id=\"eq1\" caption=\"勾股定理\"\na^2 + b^2 = c^2\n::: end equation\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var equation = FirstBlock<EquationBlock>(view);
            if (!view.BeginInPlaceEdit(equation))
            {
                throw new InvalidOperationException("未能进入公式块的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "a^2 + b^2 = c^2", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "a^2 + b^2 = c^2 + 1";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("a^2 + b^2 = c^2 + 1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("公式正文未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"eq1\"", StringComparison.Ordinal)
                || !view.Text.Contains("caption=\"勾股定理\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块头参数被改动：" + view.Text);
            }

            if (!view.Text.Contains("::: end equation", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("结束围栏被破坏：" + view.Text);
            }

            return "公式正文写回，`id` / `caption` 与结束围栏均保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>逐字内容里出现围栏行会提前结束该块——必须拒绝写回，源码不动。</summary>
    private static async Task<string> VerbatimFenceConflictRefusedAsync()
    {
        const string text = "# 标题\n\n```js\nconst a = 1;\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            view.InPlaceEditText = "第一行\n```\n第三行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            // §4.6（P4）：正文含围栏行时不再拒绝，而是**换标记**（``` → ~~~）后照常写回。
            if (!view.Text.Contains("第三行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("含围栏行的内容没有被写回：" + view.Text);
            }

            if (!view.Text.Contains("~~~", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏没有换成另一种标记：" + view.Text);
            }

            if (view.Document is not { } document || document.HasErrors
                || document.Root.Children.OfType<CodeBlock>().FirstOrDefault() is not { } reparsed
                || !string.Equals(reparsed.Code.TrimEnd('\n'), "第一行\n```\n第三行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换标记后代码内容没有逐字保留 / 无法干净回读：" + view.Text);
            }

            // 一次撤销 = 一步：回到原来的三反引号围栏。
            view.Undo();
            await view.ReparseAsync();
            if (!view.Text.Contains("```", StringComparison.Ordinal)
                || view.Text.Contains("~~~", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有回到原来的围栏：" + view.Text);
            }

            return "含围栏行的代码内容改以 `~~~` 围栏写回（内容逐字保留、干净回读、一次撤销回原）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// §4.6（P4）：正文同时占用两种围栏标记（``` 与 ~~~）时无法表达——按 8.2 / 8.7
    /// 围栏按"行首三个同种字符"闭合，换标记也避不开，此时**拒绝并说明**，源码不动。
    /// </summary>
    private static async Task<string> VerbatimFenceConflictUnavoidableAsync()
    {
        const string text = "```\n原内容\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            view.InPlaceEditText = "上\n```\n中\n~~~\n下";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("无法避让时本就该拒绝，源码却变了：" + view.Text);
            }

            if (status is null || !status.Contains("无法表达", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝原因没说清为什么表达不了：" + (status ?? "（无）"));
            }

            if (!view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("拒绝写回后编辑态被关闭（应保持以便用户修正）");
            }

            view.CancelInPlaceEdit();
            return "两种围栏标记都被正文占用时拒绝写回并说明原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>取文档中的首个指定类型块。</summary>
    private static T FirstBlock<T>(DocumentView view) where T : PrtBlock
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        return document.Root.Children.OfType<T>().FirstOrDefault()
               ?? throw new InvalidOperationException("测试文档缺少 " + typeof(T).Name);
    }

    /// <summary>
    /// 引用块内**跨多行**的段落：逐行把 `&gt; ` 前缀补回后整段替换（P1 文本层放宽）。
    /// <para>
    /// 旧行为是**拒绝**——理由是"逐行前缀无法自动补回"。放宽的依据是：前缀由块自身的列号给出
    /// （引用子块的列号就是越过 `&gt; ` 之后的位置），逐行补回是确定的，不必猜。
    /// </para>
    /// </summary>
    private static async Task<string> EditSurfaceMultiLineQuoteAsync()
    {
        const string text = "# 标题\n\n> 引用第一行\n> 引用第二行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var quote = document.Root.Children.OfType<QuoteBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("测试文档缺少引用块");
            var paragraph = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("引用块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入引用块内段落的可视化编辑态");
            }

            // 两行合成一行：目标区间跨两行，写回应把第二行一并吃掉（不再拒绝）。
            view.InPlaceEditText = "整段改写";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 整段改写", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行引用块未写回：" + view.Text);
            }

            if (view.Text.Contains("引用第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并成一行后旧的第二行仍在：" + view.Text);
            }

            // 结构未变：仍是一个引用块、一个段落。
            var reparsedQuote = FirstBlock<QuoteBlock>(view);
            var reparsedParagraph = reparsedQuote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                                    ?? throw new InvalidOperationException("写回后引用块内段落丢失");

            // 一行拆两行：每一行都要带 `> ` 前缀；回读应得到刚写下的那一行。
            if (!view.BeginInPlaceEdit(reparsedParagraph))
            {
                throw new InvalidOperationException("未能再次进入引用块内段落的编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "整段改写", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读引用块内段落不一致：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "拆成第一行\n拆成第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 拆成第一行\n> 拆成第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行写回未逐行补回引用前缀：" + view.Text);
            }

            return "引用块内的多行段落可写回（合并 / 拆分都逐行补回 `> ` 前缀）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：列表条目里的多行写法必须被挡住（过去只替换第一行，会把续行留成新段落）。</summary>
    private static async Task<string> EditSurfaceListItemMultilineRefusedAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var list = FirstBlock<ListBlock>(view);
            var item = list.Items[1];
            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的编辑态");
            }

            view.InPlaceEditText = "拆成第一行\n拆成第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被挡住时源码仍被改写：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未给出可读原因，实际提示：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "列表条目的多行写法被挡住并给出原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：条目内已有子块（续行）时，条目正文改写必须被挡住（否则会丢子块或改结构）。</summary>
    private static async Task<string> EditSurfaceListItemWithChildRefusedAsync()
    {
        const string text = "- 第一项\n  条目内的续行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var list = FirstBlock<ListBlock>(view);
            var item = list.Items[0];
            if (item.Children.Count == 0)
            {
                throw new InvalidOperationException("夹具不成立：该条目应带续行子块");
            }

            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的编辑态");
            }

            view.InPlaceEditText = "只改正文";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("带子块的条目不应用被就地改写：" + view.Text);
            }

            view.CancelInPlaceEdit();
            return "带续行子块的条目被挡住，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>顶层跨行段落（无逐行前缀）：应正常写回，换行按块内换行保留。</summary>
    private static async Task<string> EditSurfaceMultiLineParagraphAsync()
    {
        const string text = "# 标题\n\n第一行\n第二行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            view.InPlaceEditText = "改后第一行\n改后第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("改后第一行\n改后第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行段落未正确写回：" + view.Text);
            }

            return "顶层跨行段落写回正确（块内换行保留）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>引用块里的段落：命中的应当是**该段落**（而非整个引用块），且提交后 `&gt; ` 前缀保留。</summary>
    private static async Task<string> EditSurfaceQuoteChildAsync()
    {
        const string text = "# 标题\n\n> 引用**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var quote = document.Root.Children.OfType<QuoteBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("测试文档缺少引用块");
            var paragraph = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("引用块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入项内块的可视化编辑态");
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("命中的不是引用块内的段落（未落到最内层块）");
            }

            if (!string.Equals(view.InPlaceEditText, "引用加粗文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "引用文字已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 引用文字已改。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交后引用前缀丢失或内容未写回：" + view.Text);
            }

            return "命中引用块内的段落，写回后 `> ` 前缀保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>列表条目：只改该条目正文，标记与其它条目不动。</summary>
    private static async Task<string> EditSurfaceListItemAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var list = document.Root.Children.OfType<ListBlock>().FirstOrDefault()
                       ?? throw new InvalidOperationException("测试文档缺少列表块");
            var target = list.Items.Count >= 2
                ? list.Items[1]
                : throw new InvalidOperationException("列表条目不足");

            if (!view.BeginInPlaceEdit(target))
            {
                throw new InvalidOperationException("未能进入列表条目的可视化编辑态");
            }

            if (!view.IsEditingBlock(target))
            {
                throw new InvalidOperationException("命中的不是该列表条目");
            }

            if (!string.Equals(view.InPlaceEditText, "第二项", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "第二项已改";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("- 第二项已改", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("条目正文未写回：" + view.Text);
            }

            if (!view.Text.Contains("- 第一项", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其它条目被误改：" + view.Text);
            }

            return "仅目标条目正文被替换，列表标记与其它条目原样保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 回归守护：强调与链接标记**之前的文字**必须排在其前。
    /// <para>
    /// 本次改造过程中发现并修复的既有缺陷：<c>ParseRange</c> 在这两类分支里先把节点入列、
    /// 之后才冲刷累积文字，导致「普通链接：[示例](url)。」被解析成「[示例](url)。普通链接：」。
    /// 该错序会让渲染后的语序错乱，也会使写回校验误判合法内容不可写回。
    /// </para>
    /// </summary>
    private static string InlineOrderPreserved()
    {
        var emphasis = InlineEditSurfaceText("前文**重点**后文");
        if (!string.Equals(emphasis, "前文重点后文", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("强调前的文字顺序错误：" + emphasis);
        }

        var link = InlineEditSurfaceText("普通链接：[示例站点](https://example.com/)。");
        if (!string.Equals(link, "普通链接：示例站点。", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("链接前的文字顺序错误：" + link);
        }

        var image = InlineEditSurfaceText("配图：![示意图](a.png) 说明");
        if (!image.StartsWith("配图：", StringComparison.Ordinal)
            || !image.EndsWith(" 说明", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("图片前的文字顺序错误：" + image);
        }

        return "强调 / 链接 / 图片三类的「前置文字」顺序均正确";
    }

    /// <summary>把一段行内标记的可见文字按投影顺序拼接（令牌取显示文本）。</summary>
    private static string InlineEditSurfaceText(string markup)
        => string.Concat(EditInlineProjector.ProjectFromMarkup(markup)
            .Select(run => run.Kind == EditInlineKind.Token ? run.Token?.DisplayText ?? string.Empty : run.Text));

    /// <summary>编辑面里应当是「这是加粗文字。」（不含 `**`），且加粗段确实呈粗体。</summary>
    private static async Task<string> EditSurfaceShowsRenderedTextAsync()
    {
        const string text = "# 标题\n\n这是**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (!view.IsInPlaceEditing || !view.IsPreviewScrollLocked)
            {
                throw new InvalidOperationException("编辑态下预览滚动未被锁定");
            }

            if (!string.Equals(view.InPlaceEditText, "这是加粗文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不是渲染结果：" + view.InPlaceEditText);
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");
            var boldRun = FindRun(editor.Document, run => run.FontWeight == FontWeights.Bold)
                          ?? throw new InvalidOperationException("加粗段在编辑面中未呈粗体");

            if (!string.Equals(boldRun.Text, "加粗", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("加粗段文本不符：" + boldRun.Text);
            }

            view.CancelInPlaceEdit();
            return "编辑面文本＝「这是加粗文字。」，加粗段呈粗体，滚动锁定生效";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>在加粗段内追加字符后提交，源码应仍是 `**加粗新**`。</summary>
    private static async Task<string> EditSurfaceFormatInheritanceAsync()
    {
        const string text = "# 标题\n\n这是**加粗**文字。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");
            var boldRun = FindRun(editor.Document, run => run.FontWeight == FontWeights.Bold)
                          ?? throw new InvalidOperationException("编辑面中找不到加粗段");

            // 模拟「在加粗段内继续输入」：WPF 的输入落进当前 Run，格式随之继承。
            boldRun.Text += "新";

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("**加粗新**", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("提交后源码未保留加粗标记：" + view.Text);
            }

            if (view.IsInPlaceEditing || view.IsPreviewScrollLocked)
            {
                throw new InvalidOperationException("提交后编辑态 / 滚动锁定未解除");
            }

            return "新增字符继承加粗格式，写回为 `**加粗新**`";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>改动正文后，键盘按键 / 脚注 / 交叉引用三类令牌的原文应逐字保留。</summary>
    private static async Task<string> EditSurfaceTokenPreservationAsync()
    {
        const string text = "# 标题\n\n这是 [[kbd:Ctrl+S]] 与 ^[脚注] 与 [[ref:fig1]] 的段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var editor = view.InPlaceEditEditor
                         ?? throw new InvalidOperationException("编辑面控件为空");

            // 只改正文首段文字，令牌一字不动。
            var plain = FindRun(editor.Document, run => run.Text.StartsWith("这是", StringComparison.Ordinal))
                        ?? throw new InvalidOperationException("编辑面中找不到正文首段");
            plain.Text = "这里是 ";

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            foreach (var token in new[] { "[[kbd:Ctrl+S]]", "^[脚注]", "[[ref:fig1]]" })
            {
                if (!view.Text.Contains(token, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("令牌原文未保留：" + token + " / 源码=" + view.Text);
                }
            }

            return "三类令牌（键盘按键 / 脚注 / 交叉引用）原文逐字保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>行首 `//` 无法转义 → 走**降级**（行内代码保住字面写法）并给出说明；普通文字正常写回。</summary>
    private static string MarkupWriterGuardsUnsafeContent()
    {
        var softened = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("// 这不是注释") });
        if (!softened.Success)
        {
            throw new InvalidOperationException("行首 `//` 应走降级通道写回，实际被拒：" + softened.FailureReason);
        }

        if (!softened.Markup.StartsWith("`//`", StringComparison.Ordinal) || softened.Note.Length == 0)
        {
            throw new InvalidOperationException("降级结果或说明不符：『" + softened.Markup + "』／『" + softened.Note + "』");
        }

        // 无法降级的写法（反引号开头：行内代码里不能再放反引号）必须拒绝，并说明原因。
        var refused = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("``` 三连反引号") });
        if (refused.Success)
        {
            throw new InvalidOperationException("反引号开头的行应被拒绝写回，实际却通过了");
        }

        if (refused.FailureReason.Length == 0)
        {
            throw new InvalidOperationException("拒绝写回时未给出原因");
        }

        var plainResult = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("普通文字") });
        if (!plainResult.Success || !string.Equals(plainResult.Markup, "普通文字", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("普通文字写回异常：" + plainResult.FailureReason + plainResult.Markup);
        }

        return "行首 `//` 降级为「" + softened.Markup + "」并附说明；反引号开头被拒：「" + refused.FailureReason + "」";
    }

    /// <summary>含标记字符的文字应转义后可回读，且重复写回结果稳定。</summary>
    private static string MarkupWriterEscapingRoundTrip()
    {
        var runs = new[]
        {
            EditInline.NewText("价格 3*4=12，路径 C:\\temp"),
            EditInline.NewText("加粗", InlineFormat.Bold),
        };

        var first = InlineMarkupWriter.TryWrite(runs);
        if (!first.Success)
        {
            throw new InvalidOperationException("合法内容被拒绝写回：" + first.FailureReason);
        }

        // 回读 → 再写回：两次结果应完全相同（稳定），证明转义与格式标记可逆。
        var reparsed = EditInlineProjector.ProjectFromMarkup(first.Markup);
        var second = InlineMarkupWriter.TryWrite(reparsed);
        if (!second.Success || !string.Equals(first.Markup, second.Markup, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "写回稳定性不成立：首次=" + first.Markup + " 二次=" + second.Markup);
        }

        var visible = string.Concat(reparsed.Select(run => run.Kind == EditInlineKind.Token
            ? run.Token?.Markup ?? string.Empty
            : run.Text));
        if (!visible.Contains("3*4=12", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("回读后可见文字丢失标记字符：" + visible);
        }

        return "转义写回＝「" + first.Markup + "」，回读再写回逐字一致";
    }

    /// <summary>
    /// P1：行首守卫按**落点**判定——块级行首拒绝，只走行内解析的落点（单元格 / 列表项正文）放行；
    /// 且单行落点必须拒绝换行（否则会把表格行拆成两个块）。
    /// </summary>
    private static string MarkupWriterLineStartContext()
    {
        var runs = new[]
        {
            EditInline.NewText("// 这不是注释"),
            EditInline.NewText(" 以及 - 破折号"),
        };

        // 块级行首：`//` 会被解析成行注释，但 PRT 里没有它的字面写法 → 走**降级通道**
        // （行内代码保住字面写法，并给出说明）；只走行内解析的落点则直接放行、不需要降级。
        var block = InlineMarkupWriter.TryWrite(runs, MarkupTarget.BlockLines);
        if (!block.Success || block.Note.Length == 0)
        {
            throw new InvalidOperationException(
                "块级行首的 `//` 应走降级通道并附说明，实际：" + (block.Success ? "无说明" : block.FailureReason));
        }

        // 只走行内解析的落点：行首标记本来就不是结构 → 直接放行，**不**产生降级说明。
        var inline = InlineMarkupWriter.TryWrite(runs, MarkupTarget.InlineOnly);
        if (!inline.Success || inline.Note.Length != 0 || !inline.Markup.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("只走行内解析的落点应原样放行：" + inline.FailureReason + inline.Markup);
        }

        // 列表项正文：第 1 行只走行内解析 → 同样原样放行。
        var item = InlineMarkupWriter.TryWrite(runs, MarkupTarget.ListItemBody);
        if (!item.Success || item.Note.Length != 0)
        {
            throw new InvalidOperationException("列表项正文不该走降级通道：" + item.FailureReason);
        }

        // 无法降级的写法（反引号开头）在块级落点仍必须拒绝。
        var fence = InlineMarkupWriter.TryWrite(
            new[] { EditInline.NewText("``` 三连围栏") },
            MarkupTarget.BlockLines);
        if (fence.Success)
        {
            throw new InvalidOperationException("反引号开头的行在块级落点应被拒绝，实际却通过了");
        }

        // 单行落点（单元格 / 标题）不接受换行。
        var multi = InlineMarkupWriter.TryWrite(
            new[] { EditInline.NewText("甲\n乙") },
            MarkupTarget.InlineOnly);
        if (multi.Success)
        {
            throw new InvalidOperationException("单行落点应拒绝换行，实际却通过了");
        }

        return "块级行首走降级通道并附说明、行内落点原样放行、反引号开头仍拒绝、单行落点拒绝换行";
    }

    /// <summary>P1：列表项正文以 `//` 开头时按普通文字写回，条目数不变、回读仍得到同一段文字。</summary>
    private static async Task<string> ListItemLineStartLiteralAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var list = FirstBlock<ListBlock>(view);
            if (list.Items.Count < 2)
            {
                throw new InvalidOperationException("夹具列表条目不足");
            }

            var item = list.Items[1];
            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的可视化编辑态");
            }

            view.InPlaceEditText = "// 正文里的双斜杠";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("- // 正文里的双斜杠", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("列表项正文未写回字面行首标记：" + view.Text);
            }

            // 结构没变：仍是两个条目，且回读该条目仍得到同一段文字（没被当成注释丢掉）。
            var reparsed = FirstBlock<ListBlock>(view);
            if (reparsed.Items.Count != 2)
            {
                throw new InvalidOperationException("列表条目数被改坏：" + reparsed.Items.Count);
            }

            if (!view.BeginInPlaceEdit(reparsed.Items[1])
                || !string.Equals(view.InPlaceEditText, "// 正文里的双斜杠", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读列表项正文不一致：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "列表项正文里的 `//` 按普通文字写回，条目数与回读文字均正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：表格单元格以 `- ` 开头时按普通文字写回（单元格只走行内解析）。</summary>
    private static async Task<string> TableCellLineStartLiteralAsync()
    {
        const string text = "| 甲 | 乙 |\n| --- | --- |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 0))
            {
                throw new InvalidOperationException("未能进入管道表单元格编辑态");
            }

            view.InPlaceEditText = "- 1";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("| - 1 | 2 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格未写回字面行首标记：" + view.Text);
            }

            if (!view.Text.Contains("| --- | --- |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("分隔行被破坏：" + view.Text);
            }

            var reparsed = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(reparsed, 1, 0)
                || !string.Equals(view.InPlaceEditText, "- 1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读单元格内容不一致：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "单元格里的 `- ` 按普通文字写回，分隔行与回读内容均正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：单元格里的换行必须被拒绝（否则会把表格行拆成两个块），源码一字不动。</summary>
    private static async Task<string> TableCellNewlineRefusedAsync()
    {
        const string text = "| 甲 | 乙 |\n| --- | --- |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 0))
            {
                throw new InvalidOperationException("未能进入管道表单元格编辑态");
            }

            view.InPlaceEditText = "1\n2";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时源码被改动：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时未给出可读原因，实际提示：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "单元格内换行被拒绝并给出原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：令牌载荷的拆分与重建——可编辑种类必须"拆得出、建得回"，非法值必须拒绝，
    /// 插值 / 日期字面量按标准逐字保留、不可改。
    /// </summary>
    private static string TokenPayloadRoundTrip()
    {
        (EditTokenKind Kind, string Markup)[] roundTrip =
        [
            (EditTokenKind.Kbd, "[[kbd:Ctrl+S]]"),
            (EditTokenKind.Footnote, "^[见附录]"),
            (EditTokenKind.Reference, "[[ref:fig-1|图 1]]"),
            (EditTokenKind.TermLink, "{幂等性|幂等}"),
            (EditTokenKind.Image, "![分层图](img/a.png)"),
            (EditTokenKind.Contents, "[[contents depth=2 mode=numbered]]"),
        ];

        foreach (var (kind, markup) in roundTrip)
        {
            if (!EditTokenPayloads.TryDescribe(kind, markup, out var fields, out var describeReason))
            {
                throw new InvalidOperationException($"拆不出 {kind} 的载荷：{describeReason}");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                values[field.Name] = field.Value;
            }

            if (!EditTokenPayloads.TryBuild(kind, values, null, out var rebuilt, out _, out var buildReason))
            {
                throw new InvalidOperationException($"建不回 {kind} 的标记：{buildReason}");
            }

            if (!string.Equals(rebuilt, markup, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{kind} 往返不一致：『{markup}』→『{rebuilt}』");
            }
        }

        // 非法值：分隔符 / 换行会破坏令牌语法（也会破坏块结构），必须拒绝。
        (EditTokenKind Kind, string Field, string Value, string Why)[] invalid =
        [
            (EditTokenKind.Kbd, "kbd.keys", "Ctrl]]X", "闭括号"),
            (EditTokenKind.Footnote, "footnote.content", "注文]", "闭方括号"),
            (EditTokenKind.Reference, "ref.target", "fig 1", "空格"),
            (EditTokenKind.Image, "image.url", "a(1).png", "圆括号"),
            (EditTokenKind.TermLink, "term.key", "键}", "闭花括号"),
            (EditTokenKind.Contents, "contents.depth", "0", "非正层级"),
        ];

        foreach (var (kind, field, value, why) in invalid)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = value };
            if (EditTokenPayloads.TryBuild(kind, values, null, out var markup, out _, out var reason))
            {
                throw new InvalidOperationException($"{kind} 的非法值（{why}）应被拒绝，实际得到『{markup}』");
            }

            if (reason.Length == 0)
            {
                throw new InvalidOperationException($"{kind} 的非法值被拒时未给出原因");
            }
        }

        // 插值降级与日期字面量的载荷就是源码原文：不可改。
        if (EditTokenPayloads.IsEditable(EditTokenKind.Interpolation)
            || EditTokenPayloads.IsEditable(EditTokenKind.DateLiteral))
        {
            throw new InvalidOperationException("插值 / 日期字面量按标准逐字保留，不应可改载荷");
        }

        return $"{roundTrip.Length} 种令牌载荷往返一致；{invalid.Length} 类非法值均被拒绝并给出原因";
    }

    /// <summary>P1：改 kbd 载荷 → 提交 → 源码里是新的按键标记。</summary>
    private static async Task<string> TokenPayloadKbdAsync()
    {
        const string text = "按 [[kbd:Ctrl+S]] 保存。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var tokens = view.EditSurfaceTokensForTest;
            if (tokens.Count != 1 || tokens[0].Kind != EditTokenKind.Kbd)
            {
                throw new InvalidOperationException("编辑面里的令牌不符：" + tokens.Count + " 个");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["kbd.keys"] = "Ctrl+Shift+S" };
            if (!view.ApplyTokenPayloadForTest(0, values, out var reason))
            {
                throw new InvalidOperationException("改 kbd 载荷失败：" + reason);
            }

            var afterEdit = view.EditSurfaceTokensForTest;
            if (afterEdit.Count != 1 || !string.Equals(afterEdit[0].Markup, "[[kbd:Ctrl+Shift+S]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面里的令牌载荷没换：" + afterEdit[0].Markup);
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("按 [[kbd:Ctrl+Shift+S]] 保存。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("改后的载荷没写回源码：" + view.Text);
            }

            return "kbd 载荷「Ctrl+S → Ctrl+Shift+S」就地生效并写回源码";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：引用 / 脚注 / 插图的载荷都能改；非法值被拒且编辑面里的载荷不动。</summary>
    private static async Task<string> TokenPayloadKindsAsync()
    {
        const string text = "引见 [[ref:fig-1|图 1]]、脚注^[原说明]、插图 ![分层图](img/a.png)、按键 [[kbd:Esc]]。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (view.EditSurfaceTokensForTest.Count != 4)
            {
                throw new InvalidOperationException("夹具应有 4 个令牌，实际 " + view.EditSurfaceTokensForTest.Count);
            }

            ApplyToken(view, 0, "ref.target", "tbl-2", "引用目标");
            if (!string.Equals(view.EditSurfaceTokensForTest[0].Markup, "[[ref:tbl-2|图 1]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("引用载荷没换：" + view.EditSurfaceTokensForTest[0].Markup);
            }

            ApplyToken(view, 1, "footnote.content", "改后的说明", "脚注内容");
            if (!string.Equals(view.EditSurfaceTokensForTest[1].Markup, "^[改后的说明]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("脚注载荷没换：" + view.EditSurfaceTokensForTest[1].Markup);
            }

            ApplyToken(view, 2, "image.url", "img/b.png", "插图路径");
            if (!string.Equals(view.EditSurfaceTokensForTest[2].Markup, "![分层图](img/b.png)", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("插图载荷没换：" + view.EditSurfaceTokensForTest[2].Markup);
            }

            // 非法值：键名里出现 `]]` 会破坏令牌语法 → 拒绝，且编辑面里的载荷保持原样。
            var bad = new Dictionary<string, string>(StringComparer.Ordinal) { ["kbd.keys"] = "Esc]]X" };
            if (view.ApplyTokenPayloadForTest(3, bad, out var badReason))
            {
                throw new InvalidOperationException("非法 kbd 载荷本应被拒绝");
            }

            if (badReason.Length == 0
                || !string.Equals(view.EditSurfaceTokensForTest[3].Markup, "[[kbd:Esc]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝非法载荷时编辑面被改动：" + view.EditSurfaceTokensForTest[3].Markup);
            }

            view.CancelInPlaceEdit();
            return "引用 / 脚注 / 插图的载荷均可改；非法 kbd 载荷被拒且编辑面未动";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：拖动换顺序与整体删除都会随提交写回源码。
    /// <para>
    /// 夹具把两个令牌**紧邻**放置：移动元素时它两侧的文字不会跟着走（与文本编辑一致），
    /// 若中间夹着文字，移走之后那段文字会靠拢——那是真实语义，不是缺陷，故不写进期望值。
    /// </para>
    /// </summary>
    private static async Task<string> TokenChipReorderAndDeleteAsync()
    {
        const string text = "按键 [[kbd:A]][[kbd:B]] 结束。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (!view.MoveTokenForTest(0, 1))
            {
                throw new InvalidOperationException("拖动换顺序失败");
            }

            var moved = view.EditSurfaceTokensForTest;
            if (moved.Count != 2
                || !string.Equals(moved[0].Markup, "[[kbd:B]]", StringComparison.Ordinal)
                || !string.Equals(moved[1].Markup, "[[kbd:A]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换顺序后编辑面顺序不符：" + moved[0].Markup + " / " + moved[1].Markup);
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("按键 [[kbd:B]][[kbd:A]] 结束。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换顺序没写回源码：" + view.Text);
            }

            // 再进去整体删除第一个令牌（等价于选中后按 Delete）。
            var reparsed = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(reparsed))
            {
                throw new InvalidOperationException("未能再次进入可视化编辑态");
            }

            if (!view.DeleteTokenForTest(0))
            {
                throw new InvalidOperationException("整体删除令牌失败");
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (view.Text.Contains("[[kbd:B]]", StringComparison.Ordinal)
                || !view.Text.Contains("按键 [[kbd:A]] 结束。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("整体删除没写回源码：" + view.Text);
            }

            return "令牌可拖动换顺序、可整体删除，两者都写回源码";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>自检辅助：改一个令牌的单个字段（等价于在面板里改完点确定）。</summary>
    private static void ApplyToken(DocumentView view, int index, string field, string value, string label)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = value };
        if (!view.ApplyTokenPayloadForTest(index, values, out var reason))
        {
            throw new InvalidOperationException($"改{label}失败：" + reason);
        }
    }

    /// <summary>
    /// P1：行首标记无法转义时**降级**为行内代码保住字面写法（附说明），文字与块身份都不变；
    /// 反引号开头的行无法这样降级，照旧拒绝。
    /// </summary>
    private static string MarkupWriterSoftenLineStart()
    {
        (string Text, string ExpectedPrefix)[] cases =
        [
            ("// 这不是注释", "`//`"),
            ("- 破折号开头", "`-`"),
            ("> 引用模样", "`>`"),
            ("1. 有序模样", "`1.`"),
        ];

        foreach (var (text, prefix) in cases)
        {
            var result = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText(text) }, MarkupTarget.BlockLines);
            if (!result.Success)
            {
                throw new InvalidOperationException($"『{text}』应降级写回，实际被拒：" + result.FailureReason);
            }

            if (!result.Markup.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"『{text}』的降级写法不符：『{result.Markup}』");
            }

            if (result.Note.Length == 0)
            {
                throw new InvalidOperationException($"『{text}』降级后未给出说明");
            }

            var visible = string.Concat(EditInlineProjector.ProjectFromMarkup(result.Markup)
                .Select(run => run.Kind == EditInlineKind.Token ? run.Token?.Markup ?? string.Empty : run.Text));
            if (!string.Equals(visible, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"降级后文字被改动：『{visible}』≠『{text}』");
            }
        }

        // 只走行内解析的落点：那里行首标记本来就不是结构，不该走降级通道（也就没有说明）。
        var inline = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("- 单元格") }, MarkupTarget.InlineOnly);
        if (!inline.Success || inline.Note.Length != 0)
        {
            throw new InvalidOperationException("只走行内解析的落点不该走降级通道");
        }

        // 反引号族（口径 B）：降级也不可行，拒绝原因必须**具体**（点名反引号 + 指出标准依据 + 给出出口）。
        var backtick = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("正文 `代码` 片段") }, MarkupTarget.BlockLines);
        if (backtick.Success)
        {
            throw new InvalidOperationException("成对反引号本应拒绝写回，实际却写回了：" + backtick.Markup);
        }

        if (!backtick.FailureReason.Contains("反引号", StringComparison.Ordinal)
            || !backtick.FailureReason.Contains("保留符号", StringComparison.Ordinal)
            || !backtick.FailureReason.Contains("编辑此块源码", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("反引号族的拒绝原因不够具体：" + backtick.FailureReason);
        }

        return $"{cases.Length} 类行首标记降级为行内代码（文字不变、附说明）；行内落点不走降级；反引号族按口径 B 拒绝并给出具体原因";
    }

    /// <summary>P1：段落正文以 `- ` 开头时，提交走降级通道并在提示里说明。</summary>
    private static async Task<string> SoftenLineStartCommitAsync()
    {
        const string text = "普通段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            view.InPlaceEditText = "- 甲";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("`-` 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未按降级写法写回：" + view.Text);
            }

            if (status is null || !status.Contains("行内代码", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("降级时未给出提示：" + (status ?? "（无）"));
            }

            // 回读：文字仍是「- 甲」（只是那个字符带了代码样式）。
            var reparsed = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(reparsed)
                || !string.Equals(view.InPlaceEditText, "- 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("降级后文字被改动：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "行首 `-` 降级为行内代码写回，文字不变并给出提示";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：标题正文落在 `# ` 之后（只走行内解析），行首标记按普通文字写回、**不**降级成行内代码；
    /// 标题里的换行被拒绝（否则第二行会变成段落）。
    /// </summary>
    private static async Task<string> HeadingLineStartLiteralAsync()
    {
        const string text = "# 原标题\n\n正文段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var heading = FirstBlock<HeadingBlock>(view);
            if (!view.BeginInPlaceEdit(heading))
            {
                throw new InvalidOperationException("未能进入标题的可视化编辑态");
            }

            view.InPlaceEditText = "- 破折号开头";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("# - 破折号开头", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题正文未按普通文字写回：" + view.Text);
            }

            if (view.Text.Contains("`-`", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题落点不需要降级，却包成了行内代码：" + view.Text);
            }

            // 标题里的换行：必须拒绝（多行会把标题拆成两行，第二行变成段落）。
            var before = view.Text;
            var reparsed = FirstBlock<HeadingBlock>(view);
            if (!view.BeginInPlaceEdit(reparsed))
            {
                throw new InvalidOperationException("未能再次进入标题编辑态");
            }

            status = null;
            view.InPlaceEditText = "第一行\n第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题里的换行被写进了源码：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时未给出原因：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "标题正文的 `-` 按普通文字写回（不降级），标题内换行被拒绝";
        }
        finally
        {
            window.Close();
        }
    }

    // ───────────────────────────── 夹具 ─────────────────────────────

    /// <summary>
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
    private static async Task<string> PreviewEditAffordanceAsync()
    {
        const string text = "# 标题\n\n一段正文。\n\n---\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            var paragraphElement = FindPreviewElement(view, paragraph)
                ?? throw new InvalidOperationException("未找到段落的呈现元素");

            if (!ReferenceEquals(paragraphElement.Cursor, Cursors.IBeam))
            {
                throw new InvalidOperationException("可编辑段落应给出输入光标，实际为 " + paragraphElement.Cursor);
            }

            if (!view.TryBeginEditAt(paragraphElement))
            {
                throw new InvalidOperationException("按落点未能进入可视化编辑态");
            }

            if (!view.IsEditingBlock(paragraph))
            {
                throw new InvalidOperationException("进入编辑的不是落点所在的块");
            }

            view.CancelInPlaceEdit();
            await view.ReparseAsync();
            view.UpdateLayout();   // 重解析会重建预览项，需刷新布局才能取到新的呈现元素

            var divider = FirstBlock<ThematicBreakBlock>(view);
            var dividerElement = FindPreviewElement(view, divider)
                ?? throw new InvalidOperationException("未找到分隔线的呈现元素");

            if (!ReferenceEquals(dividerElement.Cursor, Cursors.Arrow))
            {
                throw new InvalidOperationException("不可编辑的分隔线应保持箭头光标");
            }

            if (view.TryBeginEditAt(dividerElement))
            {
                throw new InvalidOperationException("分隔线本不可就地编辑，应被拒绝");
            }

            return "段落落点进入编辑且光标为输入态；分隔线保持箭头并被拒绝";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>在预览里找到某个源块的渲染元素（自检用；复用生产的「最内层」走查）。</summary>
    private static FrameworkElement? FindPreviewElement(DocumentView view, PrtBlock block)
        => DocumentView.FindTaggedElement(view.Preview, tag => ReferenceEquals(tag, block));

    /// <summary>沿视觉树向上收集元素与所有祖先的源块标记（诊断用）。</summary>
    private static IEnumerable<PrtBlock> WalkAncestorsOfType(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is System.Windows.FrameworkElement { Tag: PrtBlock tagged })
            {
                yield return tagged;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
    }

    /// <summary>块属性：字段表随块类型而变。</summary>
    private static string BlockPropertyCatalogFields()
    {
        var section = new SectionBlock { Line = 1, Id = "a", Title = "t" };
        var sectionFields = BlockPropertyCatalog.Describe(section, hasTitleParameter: true, hasFreeText: false);
        foreach (var required in new[] { "id", "title", "numeration", "toc" })
        {
            if (!sectionFields.Any(field => string.Equals(field.Name, required, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("章节块字段表缺少 " + required);
            }
        }

        if (BlockPropertyCatalog.Describe(new ParagraphBlock(), false, false).Count != 0)
        {
            throw new InvalidOperationException("段落没有块头参数，字段表应为空");
        }

        var figureFields = BlockPropertyCatalog.Describe(new FigureBlock { Line = 1 }, false, false);
        if (!figureFields.Any(field => string.Equals(field.Name, "caption", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("插图块字段表缺少 caption");
        }

        // 已有自由文本标题时，标题字段的落点必须是自由文本（否则写入 title= 参数不会生效）。
        var freeTextTitle = BlockPropertyCatalog
            .Describe(section, hasTitleParameter: false, hasFreeText: true)
            .First(field => string.Equals(field.Name, "title", StringComparison.Ordinal));
        if (freeTextTitle.Target != PropertyFieldTarget.FreeText)
        {
            throw new InvalidOperationException("标题字段的落点判断错误");
        }

        return "章节块含 id / title / numeration / toc，插图块含 caption，段落为空，标题落点判断正确";
    }

    private static ParagraphBlock FirstParagraph(DocumentView view)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        return document.Root.Children.OfType<ParagraphBlock>().FirstOrDefault()
               ?? throw new InvalidOperationException("测试文档缺少段落块");
    }

    /// <summary>在编辑面文档中查找首个满足条件的 Run。</summary>
    private static Run? FindRun(FlowDocument document, Func<Run, bool> predicate)
    {
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph)
            {
                continue;
            }

            foreach (var inline in paragraph.Inlines)
            {
                if (inline is Run run && predicate(run))
                {
                    return run;
                }
            }
        }

        return null;
    }
}
