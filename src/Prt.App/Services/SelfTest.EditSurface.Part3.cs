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
}
