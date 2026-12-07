using System.Windows;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**表格与列表**（P3；<see cref="SelfTest"/> 的 partial）。
/// <para>
/// 覆盖 §4.3（列表标记互换、层级）与 §4.4（对齐行、形态互转、合并与拆分），
/// 每条都对着三条硬约束：回读等价、拒绝可解释 + 一键出口、一步一撤销。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    private static async Task<string> ListMarkerSwapAsync()
    {
        var (view, window) = await CreateViewAsync(ListMarkerFixture);
        try
        {
            // 按正文取条目：标记一改，`- 甲` 与 `2. 乙` 会被解析成两块列表，不能按"第几条"取。
            if (!view.SetListItemMarker(ListItemWithText(view, "乙"), ListMarkerKind.Ordered, out var reason))
            {
                throw new InvalidOperationException("改为有序失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("2. 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("序号没有按位置延续：" + Escape(view.Text));
            }

            if (!view.SetListItemMarker(ListItemWithText(view, "丙"), ListMarkerKind.TaskChecked, out reason))
            {
                throw new InvalidOperationException("改为任务失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("- [x] 丙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("任务标记没写对：" + Escape(view.Text));
            }

            if (!view.SetListItemMarker(ListItemWithText(view, "甲"), ListMarkerKind.Bullet, out reason))
            {
                throw new InvalidOperationException("改为无序失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("- 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("无序标记没写回：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("标记互换后源码无法干净回读");
            }

            return "无序 → 有序（按位置续号为 2.）→ 任务（已勾选）→ 无序，正文未动且干净回读";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>层级升降：整块缩进 / 反缩进（Tab / Shift+Tab 走的就是这条），一次撤销回原。</summary>
    private static async Task<string> ListIndentAsync()
    {
        var (view, window) = await CreateViewAsync(ListMarkerFixture);
        try
        {
            var before = view.Text;
            var items = FirstListItems(view);

            if (!view.IndentBlock(items[1], deeper: true))
            {
                throw new InvalidOperationException("缩进失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("  - 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("缩进没写回：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            return "条目缩进两格成为嵌套子项，一次撤销逐字回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>对齐值：只重建对齐分隔行，数据行一字不动。</summary>
    private static async Task<string> TableAlignmentAsync()
    {
        var (view, window) = await CreateViewAsync(PipeTableFixture);
        try
        {
            var dataLine = view.Text.Split('\n').First(line => line.Contains('甲', StringComparison.Ordinal)).Trim();
            var target = new TableCellTarget(FirstTable(view), 0, 1);

            if (!view.SetTableColumnAlignment(target, TableColumnAlignment.Center, out var reason))
            {
                throw new InvalidOperationException("改对齐失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("| :-: |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("对齐分隔行没写回：" + Escape(view.Text));
            }

            var afterLine = view.Text.Split('\n').First(line => line.Contains('甲', StringComparison.Ordinal)).Trim();
            if (!string.Equals(dataLine, afterLine, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("数据行被改动了：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("改对齐后源码无法干净回读");
            }

            return "第 2 列改为居中后分隔行变 `:-:`，数据行一字未动";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>形态互转：管道表 → 完整表 → 管道表（第二段带 id/caption 时应可解释地拒绝）。</summary>
    private static async Task<string> TableFormConvertAsync()
    {
        var (view, window) = await CreateViewAsync(PipeTableFixture);
        try
        {
            if (!view.ConvertTableForm(FirstTable(view), toFullTable: true, out var reason))
            {
                throw new InvalidOperationException("转为完整表失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("::: table", StringComparison.Ordinal)
                || !view.Text.Contains("::: end table", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("完整表围栏没写回：" + Escape(view.Text));
            }

            if (view.Document is not { } full || full.HasErrors
                || full.Root.Children.OfType<TableBlock>().FirstOrDefault() is null)
            {
                throw new InvalidOperationException("转为完整表后无法干净回读：" + Escape(view.Text));
            }

            // 完整表带了围栏但没带参数 → 应能转回管道表。
            if (!view.ConvertTableForm(FirstTable(view), toFullTable: false, out reason))
            {
                throw new InvalidOperationException("转回管道表失败：" + reason);
            }

            await view.ReparseAsync();
            if (view.Text.Contains("::: table", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏没去掉：" + Escape(view.Text));
            }

            if (view.Document is not { } pipe || pipe.HasErrors
                || pipe.Root.Children.OfType<PipeTableBlock>().FirstOrDefault() is null)
            {
                throw new InvalidOperationException("转回管道表后无法干净回读：" + Escape(view.Text));
            }

            // 带块头参数（id / caption）的完整表转管道表会丢参数 → 必须拒绝并说明。
            const string withParams = "::: table id=\"t-1\" caption=\"表题\"\n| 列一 | 列二 |\n| :-- | --: |\n| 甲 | 乙 |\n::: end table\n";
            var (view2, window2) = await CreateViewAsync(withParams);
            try
            {
                if (view2.ConvertTableForm(FirstTable(view2), toFullTable: false, out var refused))
                {
                    throw new InvalidOperationException("带 id / 题注的完整表转管道表应当被拒绝");
                }

                if (!refused.Contains("会丢掉", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("拒绝原因没说清代价：" + refused);
                }

                if (!string.Equals(view2.Text, withParams, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("被拒的转换改动了源码");
                }
            }
            finally
            {
                window2.Close();
            }

            return "管道表 → 完整表 → 管道表都干净回读；带 id / 题注时拒绝并说明会丢参数";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>合并：只允许合并空格；合并后模型不再支持单元格级编辑（要能解释）。</summary>
    private static async Task<string> TableMergeAsync()
    {
        const string text = "| 列一 | 列二 | 列三 |\n| :-- | :-- | :-- |\n| 甲 |  | 丙 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // 行序号按"表头行 + 数据行"排：第 0 行是表头，第 1 行才是 `| 甲 |  | 丙 |`。
            var table = FirstTable(view);
            if (!view.MergeTableCell(new TableCellTarget(table, 1, 1), horizontal: true, out var reason))
            {
                throw new InvalidOperationException("合并空格失败：" + reason);
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("| ++ |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并标记没写回：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("合并后源码无法干净回读");
            }

            // 有内容的格：必须拒绝（合并会丢内容）。
            const string withContent = "| 列一 | 列二 |\n| :-- | :-- |\n| 甲 | 乙 |\n";
            var (view2, window2) = await CreateViewAsync(withContent);
            try
            {
                if (view2.MergeTableCell(new TableCellTarget(FirstTable(view2), 1, 1), horizontal: true, out var refused))
                {
                    throw new InvalidOperationException("合并有内容的格应当被拒绝");
                }

                if (!refused.Contains("有内容", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("拒绝原因没说明会丢内容：" + refused);
                }

                if (!string.Equals(view2.Text, withContent, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("被拒的合并改动了源码");
                }
            }
            finally
            {
                window2.Close();
            }

            // 含合并的表整类拒绝单元格级定位（§4.4「整类拒绝」那一行）——理由必须说清楚。
            const string merged = "| 列一 | 列二 | 列三 |\n| :-- | :-- | :-- |\n| 甲 | ++ | 丙 |\n";
            var (view3, window3) = await CreateViewAsync(merged);
            try
            {
                if (view3.MergeTableCell(new TableCellTarget(FirstTable(view3), 1, 0), horizontal: false, out var mergedReason))
                {
                    throw new InvalidOperationException("含合并的表不该允许再做单元格级合并");
                }

                if (!mergedReason.Contains("合并", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("含合并表的拒绝原因没说清：" + mergedReason);
                }
            }
            finally
            {
                window3.Close();
            }

            return "空格可合并（写回 `++`）并干净回读；有内容的格与含合并表都被拒绝并说明原因";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>拆分：含合并的表也要能拆（按源码行清标记），一次撤销回原。</summary>
    private static async Task<string> TableSplitAsync()
    {
        const string text = "| 列一 | 列二 | 列三 |\n| :-- | :-- | :-- |\n| 甲 | ++ | 丙 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var table = FirstTable(view);

            if (!view.SplitTableMerges(table, wholeTable: true, onlyLine: 0, out var reason))
            {
                throw new InvalidOperationException("拆开整表失败：" + reason);
            }

            await view.ReparseAsync();
            if (view.Text.Contains("++", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并标记没清掉：" + Escape(view.Text));
            }

            if (!view.Text.Contains("| 甲 |  | 丙 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("清标记时动了别的格：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("拆分后源码无法干净回读");
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            // 没有合并标记的表上拆开 → 可解释地拒绝（另起一份干净夹具，别再动上面那张表）。
            const string plain = "| 列一 | 列二 |\n| :-- | :-- |\n| 甲 | 乙 |\n";
            var (view2, window2) = await CreateViewAsync(plain);
            try
            {
                if (view2.SplitTableMerges(FirstTable(view2), wholeTable: true, onlyLine: 0, out var refused))
                {
                    throw new InvalidOperationException("没有合并标记时不该报成功");
                }

                if (!refused.Contains("没有合并", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("拆空的拒绝原因不明确：" + refused);
                }
            }
            finally
            {
                window2.Close();
            }

            return "含合并表整表拆开（标记清除、其余格未动）一次撤销回原；无合并时拒绝并说明";
        }
        finally
        {
            window.Close();
        }
    }

    // ─────────────────────────────── 夹具 ───────────────────────────────

    private static List<ListItemBlock> FirstListItems(DocumentView view)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        var list = document.Root.Children.OfType<ListBlock>().FirstOrDefault()
                   ?? throw new InvalidOperationException("夹具缺少列表块");
        return list.Items;
    }

    /// <summary>
    /// 按正文片段找列表条目（跨全部顶层列表块）。
    /// <para>
    /// 不能按"第几条"取：把 `- 甲` 改成 `2. 乙` 之后，同一份源码会被解析成**两块**列表，
    /// 索引立刻失效——按正文找才稳。
    /// </para>
    /// </summary>
    private static ListItemBlock ListItemWithText(DocumentView view, string fragment)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        foreach (var list in document.Root.Children.OfType<ListBlock>())
        {
            foreach (var item in list.Items)
            {
                if (LineTextOf(view, item.Line).Contains(fragment, StringComparison.Ordinal))
                {
                    return item;
                }
            }
        }

        throw new InvalidOperationException("找不到正文含「" + fragment + "」的列表条目");
    }

    private static string LineTextOf(DocumentView view, int line)
    {
        var lines = view.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        return line >= 1 && line <= lines.Length ? lines[line - 1] : string.Empty;
    }

    private static PrtBlock FirstTable(DocumentView view)
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        foreach (var block in document.Root.Children)
        {
            if (block is PipeTableBlock or TableBlock)
            {
                return block;
            }
        }

        throw new InvalidOperationException("夹具缺少表格块");
    }

    private static string Escape(string text) => text.Replace("\n", "⏎", StringComparison.Ordinal);
}
