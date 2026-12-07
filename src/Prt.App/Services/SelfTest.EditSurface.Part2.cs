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
}
