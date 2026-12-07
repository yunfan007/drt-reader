using System.Text;
using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>
/// 两种表格写法之间的确定性转换（标准 9.3）。
/// <para>
/// 两个方向都只写**块体行**（不含 <c>::: table</c> 围栏），调用方负责围栏与块头参数。
/// 语义口径以模型为准：列名、对齐、`^N` / `vM` 都从 <see cref="TableModel"/> 读，
/// 不从源文本反推——源文本里的转义、补齐与对齐空格各不相同，反推一定会出错。
/// </para>
/// <para>
/// 反方向（声明式 → 管道表）是**有损**的：列类型、列宽、空值记号、行标题与多行表头
/// 在管道表里没有对应表达（9.3 的「反方向有损」）。这些损失逐项报给调用方，
/// 由它决定是拒绝还是告知后照做；转换器自己不做取舍。
/// </para>
/// </summary>
public static class TableFormConverter
{
    /// <summary>管道表 → 声明式表格（9.1 → 9.2）。无损失。</summary>
    /// <param name="model">管道表的模型。</param>
    /// <param name="alignments">各列对齐（模型里没有列声明时用它生成 <c>align=</c>）。</param>
    public static IReadOnlyList<string> ToDeclaredLines(TableModel model, IReadOnlyList<TableAlignment?>? alignments = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        var aligns = alignments ?? model.Alignments;

        var names = ColumnNames(model);
        var lines = new List<string>();
        for (var i = 0; i < model.ColumnCount; i++)
        {
            var builder = new StringBuilder("### ").Append(names[i]);
            if (i < aligns.Count && aligns[i] is { } align && align != TableAlignment.Left)
            {
                builder.Append(" | align=").Append(AlignText(align));
            }

            lines.Add(builder.ToString());
        }

        // 9.3.2：表头行的文本就是列名，因此不再重复写一行 ::header——
        // 声明式表格没有 ::header 时表头自动取列名，写两遍会让表头出现两次。
        if (model.BodyRows.Count > 0)
        {
            lines.Add("::body");
            AppendDeclaredRows(lines, model.BodyRows);
        }

        if (model.FooterRows.Count > 0)
        {
            lines.Add("::footer");
            AppendDeclaredRows(lines, model.FooterRows);
        }

        return lines;
    }

    /// <summary>
    /// 声明式表格 → 管道表（9.2 → 9.1）。有损：返回的损失项非空时调用方应据其拒绝或提示。
    /// </summary>
    public static IReadOnlyList<string> ToPipeLines(TableModel model, out IReadOnlyList<string> losses)
    {
        ArgumentNullException.ThrowIfNull(model);
        var lost = new List<string>();

        if (model.HeaderRows.Count > 1)
        {
            lost.Add($"表头有 {model.HeaderRows.Count} 行");
        }

        for (var i = 0; i < model.Columns.Count; i++)
        {
            var column = model.Columns[i];
            if (!string.Equals(column.ValueType, "Text", StringComparison.OrdinalIgnoreCase))
            {
                lost.Add($"列「{column.Name}」的 type={column.ValueType}");
            }

            if (!string.IsNullOrWhiteSpace(column.Width))
            {
                lost.Add($"列「{column.Name}」的 width={column.Width}");
            }

            if (!string.IsNullOrEmpty(column.NullToken))
            {
                lost.Add($"列「{column.Name}」的 null={column.NullToken}");
            }
        }

        foreach (var row in model.HeaderRows.Concat(model.BodyRows).Concat(model.FooterRows))
        {
            if (row.RowTitle.Length > 0)
            {
                lost.Add($"行标题「{row.RowTitle}」");
            }
        }

        losses = lost;

        var lines = new List<string>();
        // 管道表只能有一个表头行：有 ::header 时用它的格文本，否则用列名（9.3.3）。
        var header = model.HeaderRows.Count == 1
            ? model.HeaderRows[0].Cells.Select(cell => EscapePipe(cell.RawText.Trim())).ToList()
            : ColumnNames(model).Select(EscapePipe).ToList();
        lines.Add(BuildPipeRow(header));
        lines.Add(BuildPipeSeparator(model));

        AppendPipeRows(lines, model.BodyRows);
        if (model.FooterRows.Count > 0 || model.HasFooterSeparator)
        {
            lines.Add("|==|");
            AppendPipeRows(lines, model.FooterRows);
        }

        return lines;
    }

    /// <summary>列名（9.3.2）：管道表取表头文本，空或含分隔符时改用「列N」。</summary>
    private static List<string> ColumnNames(TableModel model)
    {
        var names = new List<string>(model.ColumnCount);
        if (model.IsDeclared)
        {
            foreach (var column in model.Columns)
            {
                names.Add(column.Name);
            }

            return names;
        }

        var header = model.HeaderRows.Count == 1 ? model.HeaderRows[0] : null;
        for (var i = 0; i < model.ColumnCount; i++)
        {
            var text = i < (header?.Cells.Count ?? 0) ? UnescapePipe(header!.Cells[i].RawText).Trim() : string.Empty;
            names.Add(IsUsableColumnName(text) ? text : $"列{i + 1}");
        }

        return names;
    }

    private static bool IsUsableColumnName(string text)
        => text.Length > 0
            && !text.Contains(':', StringComparison.Ordinal)
            && !text.Contains('|', StringComparison.Ordinal);

    private static void AppendDeclaredRows(List<string> lines, List<TableRowData> rows)
    {
        var index = 0;
        foreach (var row in rows)
        {
            index++;
            var builder = new StringBuilder("Line ").Append(index);
            foreach (var cell in row.Cells)
            {
                // 被合并占用的位置“不再书写”（9.2.5）——跳过即正确，不需要占位符。
                if (cell.IsCovered)
                {
                    continue;
                }

                builder.Append(" :: ").Append(EscapeDeclared(cell.RawText.Trim()));
                if (cell.ColumnSpan > 1)
                {
                    builder.Append(" ^").Append(cell.ColumnSpan);
                }
                else if (cell.RowSpan > 1)
                {
                    builder.Append(" v").Append(cell.RowSpan);
                }
            }

            lines.Add(builder.ToString());
        }
    }

    private static void AppendPipeRows(List<string> lines, List<TableRowData> rows)
    {
        // 先排一张文本网格，再回填合并标记：`++N` 落在主格右侧一格，
        // `^^M` 落在主格下方一行的同列（9.1 的两套记号各自独立成格）。
        var grid = new List<string[]>(rows.Count);
        foreach (var row in rows)
        {
            var cells = new string[row.Cells.Count];
            Array.Fill(cells, string.Empty);
            grid.Add(cells);
        }

        for (var r = 0; r < rows.Count; r++)
        {
            for (var c = 0; c < rows[r].Cells.Count; c++)
            {
                var cell = rows[r].Cells[c];
                if (cell.IsCovered)
                {
                    continue;
                }

                grid[r][c] = EscapePipe(cell.RawText.Trim());
                if (cell.ColumnSpan > 1 && c + 1 < grid[r].Length)
                {
                    grid[r][c + 1] = "++" + cell.ColumnSpan.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                if (cell.RowSpan > 1 && r + 1 < grid.Count && c < grid[r + 1].Length)
                {
                    grid[r + 1][c] = "^^" + cell.RowSpan.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }

        foreach (var cells in grid)
        {
            lines.Add(BuildPipeRow(cells));
        }
    }

    private static string BuildPipeRow(IReadOnlyList<string> cells)
        => "| " + string.Join(" | ", cells) + " |";

    private static string BuildPipeSeparator(TableModel model)
    {
        var cells = new List<string>(model.ColumnCount);
        for (var i = 0; i < model.ColumnCount; i++)
        {
            var align = i < model.Columns.Count
                ? model.Columns[i].Align
                : i < model.Alignments.Count ? model.Alignments[i] : null;
            cells.Add(align switch
            {
                TableAlignment.Center => ":-:",
                TableAlignment.Right => "--:",
                _ => ":--",
            });
        }

        return BuildPipeRow(cells);
    }

    private static string AlignText(TableAlignment align) => align switch
    {
        TableAlignment.Center => "center",
        TableAlignment.Right => "end",
        _ => "start",
    };

    /// <summary>管道表格内文本 → 字面文本：`\|` 还原竖线、`\\` 还原反斜杠（5.3）。</summary>
    private static string UnescapePipe(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\\' or '|')
            {
                builder.Append(text[i + 1]);
                i++;
                continue;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }

    /// <summary>字面文本 → 声明式单元格：只需转义 `::`，以及会被误读成合并标记的行尾 `^` / `v`（9.2.5）。</summary>
    private static string EscapeDeclared(string text)
    {
        var escaped = text.Replace("::", "\\::", StringComparison.Ordinal);
        if (escaped.EndsWith('^') || escaped.EndsWith('v'))
        {
            escaped = escaped[..^1] + "\\" + escaped[^1];
        }

        return escaped;
    }

    /// <summary>字面文本 → 管道表格：竖线必须转义（9.3.4 的有损一步）。</summary>
    private static string EscapePipe(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal);
}

