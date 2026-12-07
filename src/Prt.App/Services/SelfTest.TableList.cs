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
    private const string ListMarkerFixture = "- 甲\n- 乙\n- 丙\n";

    private const string PipeTableFixture =
        "# 表\n\n| 列一 | 列二 |\n| :-- | --: |\n| 甲 | 乙 |\n";

    /// <summary>自检用例组：表格与列表。</summary>
    private static async Task RunTableListCasesAsync(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.TableList))
        {
            return;
        }

        await runner.CheckAsync("列表：无序 / 有序 / 任务标记互换（缩进与正文不动）", ListMarkerSwapAsync);
        await runner.CheckAsync("列表：层级升降（Tab / Shift+Tab 等价操作）", ListIndentAsync);
        await runner.CheckAsync("表格：改本列对齐值只动对齐分隔行", TableAlignmentAsync);
        await runner.CheckAsync("表格：管道表 ↔ 完整表形态互转", TableFormConvertAsync);
        await runner.CheckAsync("表格：合并空格成功后模型不再支持单元格编辑（可解释）", TableMergeAsync);
        await runner.CheckAsync("表格：拆开合并标记（含合并表也能拆）", TableSplitAsync);
        await runner.CheckAsync("列表：条目内插入子块（缩进按条目结构、解析为条目子级）", ListItemChildInsertAsync);
        await runner.CheckAsync("列表：条目子块可编辑（多行按子块缩进写回）", ListItemChildEditAsync);
        await runner.CheckAsync("列表：条目子块可整块删除（条目本身留下）", ListItemChildDeleteAsync);
        runner.Check("表格：单元格内多块的拒绝口径（标准依据 + 一键出口）", TableCellMultiBlockRefusal);
        await runner.CheckAsync("表格元数据：每格 span 与源码逐字一致、一一对应由映射层保证", TableCellSpanContractAsync);
        await runner.CheckAsync("表格：含合并的表也能增删列（映射层保证不错位）", TableColumnWithMergesAsync);
        await runner.CheckAsync("表格：表头行在界面上可见（独立行样式）", TableHeaderRowVisibleAsync);
        RunDeclaredTableCases(runner);
        RunDocumentHeaderCases(runner);
    }

    /// <summary>
    /// 表头行**可见**（§4.4 第 2 行）：渲染器给表头行更重的字重（`SemiBold`）与不同底色，
    /// 数据行是常规字重。断言钉住这一条，避免以后调样式时把表头行"揉平"。
    /// <para>对齐分隔行本就不该作为一行显示——它是元数据（对齐值），其效果体现在单元格对齐上，
    /// 并由「本列左对齐 / 居中 / 右对齐」菜单就地改。</para>
    /// </summary>
    private static async Task<string> TableHeaderRowVisibleAsync()
    {
        const string text = "| 列一 | 列二 |\n| :-- | --: |\n| 甲 | 乙 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            // 单元格文本是以 Inlines（Run）形式放进去的，`TextBlock.Text` 是空的——
            // 这里把 Inlines 拼起来、去掉两侧留白再比对（渲染时格内会带留白）。
            var texts = DescendantsOf<System.Windows.Controls.TextBlock>(view.Preview)
                .Select(block => (Block: block, Text: InlineTextOf(block).Trim()))
                .Where(pair => pair.Text.Length > 0)
                .ToList();

            var header = texts.FirstOrDefault(pair => pair.Text == "列一").Block;
            var body = texts.FirstOrDefault(pair => pair.Text == "乙").Block;

            if (header is null || body is null)
            {
                throw new InvalidOperationException(
                    "预览里没找到表头 / 数据行的文本（找到：" + string.Join("、", texts.Select(pair => pair.Text)) + "）");
            }

            if (header.FontWeight.ToOpenTypeWeight() <= body.FontWeight.ToOpenTypeWeight())
            {
                throw new InvalidOperationException(
                    $"表头行字重应重于数据行，实得 {header.FontWeight} vs {body.FontWeight}");
            }

            return $"表头行字重 {header.FontWeight} 重于数据行 {body.FontWeight}（独立行样式可见）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>取可视树里的全部指定类型元素（自检里用来断言渲染结果）。</summary>
    private static IEnumerable<T> DescendantsOf<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T typed)
            {
                yield return typed;
            }

            foreach (var nested in DescendantsOf<T>(child))
            {
                yield return nested;
            }
        }
    }

    /// <summary>取 TextBlock 的实际文本（内容以 Inlines / Run 形式放入，`Text` 属性是空的）。</summary>
    private static string InlineTextOf(System.Windows.Controls.TextBlock block)
    {
        if (block.Inlines.Count == 0)
        {
            return block.Text;
        }

        var text = new System.Text.StringBuilder();
        foreach (var inline in block.Inlines)
        {
            switch (inline)
            {
                case System.Windows.Documents.Run run:
                    text.Append(run.Text);
                    break;
                case System.Windows.Documents.LineBreak:
                    text.Append('\n');
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// 表格元数据契约（P3，§4.4 第 1 行）：解析器切分时给出的每格区间必须能在源码行上**逐字**切回该格文本，
    /// 且"模型格 ↔ 源码分段"是否一一对应（<c>MatchesSource</c>）必须是事实描述——
    /// 合并表为真、被补齐的行必须为假。
    /// </summary>
    private static async Task<string> TableCellSpanContractAsync()
    {
        const string text =
            "| 列一 | 列二 | 列三 |\n| :-- | :-- | :-- |\n| 甲 | ++ | 丙 |\n\n"
            + "| 一 | 二 | 三 |\n| :-- | --: | :-: |\n| 只一格 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var tables = document.Root.Children.Where(block => block is PipeTableBlock or TableBlock).ToList();
            if (tables.Count != 2)
            {
                throw new InvalidOperationException("夹具应解析出两张表，实得 " + tables.Count);
            }

            var merged = TableRowsOf(tables[0]);
            var padded = TableRowsOf(tables[1]);

            var rowsChecked = 0;
            var cellsChecked = 0;
            foreach (var row in merged.Concat(padded))
            {
                var line = LineTextOf(view, row.Line);
                var expected = SplitRowIndependently(line);
                if (row.SourceCellCount != expected.Count)
                {
                    throw new InvalidOperationException(
                        $"第 {row.Line} 行：映射层记的分段数 {row.SourceCellCount} 与源码切出的 {expected.Count} 不一致");
                }

                foreach (var cell in row.Cells)
                {
                    if (!cell.HasSourceSpan)
                    {
                        continue;
                    }

                    var slice = line.Substring(cell.SourceStart, cell.SourceLength);
                    if (!string.Equals(slice, cell.RawText, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"第 {row.Line} 行：span 切回的是「{slice}」，模型里是「{cell.RawText}」");
                    }

                    cellsChecked++;
                }

                rowsChecked++;
            }

            // 两张表各 2 个模型行（表头 + 表体；分隔行不是模型行）= 4 行；格数 3+3+3+1 = 10。
            if (rowsChecked != 4 || cellsChecked != 10)
            {
                throw new InvalidOperationException($"覆盖不足：{rowsChecked} 行 / {cellsChecked} 格（应为 4 行 / 10 格）");
            }

            // 合并表：一一对应（合并标记格与被覆盖格都留着、都有区间）。
            if (merged.Exists(row => !row.MatchesSource))
            {
                throw new InvalidOperationException("含合并的表应当仍然一一对应");
            }

            var marker = merged[1].Cells.FirstOrDefault(cell => cell.IsMergeMarker)
                         ?? throw new InvalidOperationException("合并标记格没有被识别");
            if (!string.Equals(marker.RawText.Trim(), "++", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并标记格的文本不对：" + marker.RawText);
            }

            // 被补齐的行：必须为假（凭空补出来的格没有源码区间，按格下标改源码会错位）。
            var shortRow = padded.Last();
            if (shortRow.MatchesSource || shortRow.SourceCellCount != 1)
            {
                throw new InvalidOperationException(
                    $"被补齐的行应判为不对应（分段数 {shortRow.SourceCellCount}、格数 {shortRow.Cells.Count}）");
            }

            if (shortRow.Cells[1].HasSourceSpan)
            {
                throw new InvalidOperationException("补齐出来的格不该有源码区间");
            }

            return "6 行 10 格的 span 都能逐字切回；合并表判为一一对应、被补齐的行判为不对应";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>含合并的表也能增删列：合并标记原样保留，增列后元数据仍一一对应。</summary>
    private static async Task<string> TableColumnWithMergesAsync()
    {
        const string text = "| 列一 | 列二 | 列三 |\n| :-- | :-- | :-- |\n| 甲 | ++ | 丙 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstTable(view);
            view.RunStructureOperationForTest(table, rowIndex: 1, cellIndex: 1, DocumentView.StructureOperation.InsertColumnRight);
            await view.ReparseAsync();

            if (!view.Text.Contains("| ++ |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("增列后合并标记没保住：" + Escape(view.Text));
            }

            var after = FirstTable(view);
            var rows = TableRowsOf(after);
            foreach (var row in rows)
            {
                if (!row.MatchesSource)
                {
                    throw new InvalidOperationException("增列后模型格与源码分段不再一一对应：" + Escape(view.Text));
                }

                if (row.SourceCellCount != 4)
                {
                    throw new InvalidOperationException(
                        $"增列后每行应为 4 格，第 {row.Line} 行是 {row.SourceCellCount} 格：" + Escape(view.Text));
                }
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("增列后无法干净回读：" + Escape(view.Text));
            }

            // 含合并的表**仍**拒绝行级结构操作（那会破坏合并关系），理由要说清并指出可用的操作。
            view.RunStructureOperationForTest(FirstTable(view), rowIndex: 1, cellIndex: 1, DocumentView.StructureOperation.DeleteRow);
            await view.ReparseAsync();
            var text2 = view.Text;
            view.RunStructureOperationForTest(FirstTable(view), rowIndex: 1, cellIndex: 1, DocumentView.StructureOperation.InsertRowAbove);
            await view.ReparseAsync();
            if (!string.Equals(view.Text, text2, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("含合并的表不该允许行级增删：" + Escape(view.Text));
            }

            return "含合并表增列成功（`++` 保住、4 格一一对应、干净回读）；行级增删仍被拒绝";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>取表格块的全部模型行（表头 + 表体 + 表尾）。</summary>
    private static List<TableRowData> TableRowsOf(PrtBlock block)
    {
        var model = block switch
        {
            PipeTableBlock pipe => pipe.Table,
            TableBlock table => table.Table,
            _ => null,
        };

        if (model is null)
        {
            throw new InvalidOperationException("该块不是表格");
        }

        var rows = new List<TableRowData>();
        rows.AddRange(model.HeaderRows);
        rows.AddRange(model.BodyRows);
        rows.AddRange(model.FooterRows);
        return rows;
    }

    /// <summary>测试自带的独立切分（与解析器实现不同，用来对照）：夹具里没有 `\|`，无需转义处理。</summary>
    private static List<string> SplitRowIndependently(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed.Split('|').ToList();
    }

    /// <summary>
    /// 单元格内多块（§4.4 第 6 行）：PRT 的单元格内容按标准是**行内**的（7.1「行内标记均不跨行」、
    /// 10.2 / 10.3 只给单元格定义 `++` / `^^`），没有多行 / 列表 / 代码块的字面写法——
    /// 所以这里交付的是"拒绝 + 标准依据 + 一键源码出口"，而不是硬造一个语法。
    /// </summary>
    private static string TableCellMultiBlockRefusal()
    {
        var write = InlineMarkupWriter.TryWrite(
            new[] { EditInline.NewText("第一行\n第二行") },
            MarkupTarget.InlineOnly);

        if (write.Success)
        {
            throw new InvalidOperationException("单元格多行写回本应被拒绝，实际却成功了：" + write.Markup);
        }

        if (!write.FailureReason.Contains("行内", StringComparison.Ordinal)
            || !write.FailureReason.Contains("编辑此块源码", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("拒绝原因没有标准依据 / 没有给出出口：" + write.FailureReason);
        }

        return "单元格多行写回被拒绝，理由给出标准依据（单元格内容按标准是行内的）与一键源码出口";
    }

    /// <summary>条目内插入子块：缩进 = 条目缩进 + 2，重新解析后成为该条目的子块。</summary>
    private static async Task<string> ListItemChildInsertAsync()
    {
        const string text = "- 甲\n- 乙\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var item = ListItemWithText(view, "甲");

            if (!view.InsertSnippetAtForTest(item, "base.code", BlockInsertPosition.Inside, out var reason))
            {
                throw new InvalidOperationException("条目内插入失败：" + reason);
            }

            await view.ReparseAsync();

            if (!view.Text.Contains("  ```", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("子块没有按条目结构缩进：" + Escape(view.Text));
            }

            var after = ListItemWithText(view, "甲");
            if (after.Children.OfType<CodeBlock>().FirstOrDefault() is null)
            {
                throw new InvalidOperationException("插入的块没有成为该条目的子块：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("条目内插入后无法干净回读");
            }

            // 子块必须落在条目与下一条之间（不能掉到列表外面）。
            if (view.Text.IndexOf("  ```", StringComparison.Ordinal) > view.Text.IndexOf("- 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("子块落到了下一条之后：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            return "条目内插入代码块（缩进 2 空格）→ 解析为该条目的子块，一次撤销回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>条目子块可就地编辑：多行内容按**子块自己的缩进**逐行写回（P1 时被挡下的那一类）。</summary>
    private static async Task<string> ListItemChildEditAsync()
    {
        const string text = "- 甲\n  子段落。\n- 乙\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var child = ListItemWithText(view, "甲").Children.OfType<ParagraphBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("夹具没有条目子段落");

            if (!view.BeginInPlaceEdit(child))
            {
                throw new InvalidOperationException("条目子块无法进入就地编辑");
            }

            view.InPlaceEditText = "第一行\n第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("  第一行\n  第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("子块多行没有按子块缩进写回：" + Escape(view.Text));
            }

            var reparsed = ListItemWithText(view, "甲");
            if (reparsed.Children.OfType<ParagraphBlock>().FirstOrDefault() is not { } paragraph)
            {
                throw new InvalidOperationException("写回后子块丢了：" + Escape(view.Text));
            }

            // 子段落仍属该条目（没有因为换行掉出列表），且第一行确实是新内容。
            if (!LineTextOf(view, paragraph.Line).Contains("第一行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("子块内容没写对：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("子块多行写回后无法干净回读");
            }

            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有逐字回原：" + Escape(view.Text));
            }

            return "条目子段落改成两行 → 两行都带子块缩进写回并干净回读，一次撤销回原";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>条目子块可整块删除：删掉子块，条目本身与相邻条目都留下。</summary>
    private static async Task<string> ListItemChildDeleteAsync()
    {
        const string text = "- 甲\n  子段落。\n- 乙\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var child = ListItemWithText(view, "甲").Children.OfType<ParagraphBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("夹具没有条目子段落");

            view.SelectBlockForTest(child);
            if (!view.DeleteSelectedBlocks())
            {
                throw new InvalidOperationException("删除条目子块失败");
            }

            await view.ReparseAsync();
            if (view.Text.Contains("子段落", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("子块没删掉：" + Escape(view.Text));
            }

            if (!view.Text.Contains("- 甲", StringComparison.Ordinal)
                || !view.Text.Contains("- 乙", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("删子块时把条目也删了：" + Escape(view.Text));
            }

            if (view.Document is not { } document || document.HasErrors)
            {
                throw new InvalidOperationException("删子块后无法干净回读");
            }

            return "条目子块整块删除（含其源区间），两个条目都完好且干净回读";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>列表标记互换：只替换标记段，正文与缩进一字不动。</summary>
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

