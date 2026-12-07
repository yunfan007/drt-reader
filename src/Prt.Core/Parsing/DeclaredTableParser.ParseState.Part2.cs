using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 声明式表格解析器（标准 9.2：列声明 <c>###</c> + 行区 <c>::header</c>/<c>::body</c>/<c>::footer</c>
/// + 行 <c>Line 序号 [行标题] :: 单元格 …</c>）。
/// <para>
/// 与管道表的差别不是"另一种写法"，而是结构来源不同：列数由列声明决定、列有名有类型、
/// 合并写在内容末尾（<c>^N</c> / <c>vM</c>）、空位交给解析器。因此本解析器独立于
/// <see cref="TableParser"/>，只共用 <see cref="TableModel"/> 这层结果模型——渲染器不必知道表格是怎么写的。
/// </para>
/// </summary>
internal static partial class DeclaredTableParser
{
    private sealed partial class ParseState
    {
        private void ReadCells(string body, RowSpec spec, int line)
        {
            var segments = SplitCells(body);
            foreach (var segment in segments)
            {
                var spec2 = CellSpec.Parse(segment);
                if (spec2 is null)
                {
                    continue;
                }

                var named = ResolveNamed(spec2.Content);
                if (named >= 0)
                {
                    spec2.NamedIndex = named;
                    spec2.Content = spec2.Content[(spec2.Content.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim();
                }

                spec.Cells.Add(spec2);
            }

            if (spec.Cells.Count == 0)
            {
                spec.Cells.Add(new CellSpec { Content = string.Empty });
            }
        }

        /// <summary>把单元格内容开头的「列名:」解析成列下标；不是具名单元格时返回 -1。</summary>
        private int ResolveNamed(string content)
        {
            if (content.StartsWith('\\'))
            {
                return -1;   // `\备注: …`：强制按位置单元格处理（9.2.3）
            }

            var colon = content.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                return -1;
            }

            var name = content[..colon].Trim();
            return Columns.FindIndex(c => string.Equals(c.Name, name, StringComparison.Ordinal));
        }

        // ── 组装网格（9.2.5 / 9.2.4） ──────────────────────────────────

        public TableModel? Build()
        {
            var model = new TableModel { ColumnCount = Columns.Count };
            model.Columns.AddRange(Columns);
            foreach (var column in Columns)
            {
                model.Alignments.Add(column.Align);
            }

            var sections = new[] { TableRowSection.Header, TableRowSection.Body, TableRowSection.Footer };
            foreach (var section in sections)
            {
                var specs = Rows.Where(r => r.Section == section).ToList();
                if (!BuildSection(specs, section, model))
                {
                    return null;
                }
            }

            if (model.HeaderRows.Count == 0 && Columns.Count > 0)
            {
                model.HeaderRows.Add(BuildSyntheticHeader());
            }

            return model;
        }

        private bool BuildSection(List<RowSpec> specs, TableRowSection section, TableModel model)
        {
            var grid = new TableCellData?[specs.Count][];
            for (var i = 0; i < specs.Count; i++)
            {
                grid[i] = new TableCellData?[Columns.Count];
            }

            var vertical = new Dictionary<(int Row, int Column), TableCellData>();
            for (var r = 0; r < specs.Count; r++)
            {
                if (!PlaceRow(specs[r], r, grid, vertical, specs.Count, section))
                {
                    return false;
                }
            }

            return EmitRows(specs, grid, section, model, vertical);
        }

        /// <summary>把一行的单元格落进网格，并展开 <c>^N</c> / <c>vM</c> 占位。</summary>
        private bool PlaceRow(
            RowSpec spec,
            int rowIndex,
            TableCellData?[][] grid,
            Dictionary<(int Row, int Column), TableCellData> vertical,
            int rowCount,
            TableRowSection section)
        {
            foreach (var cell in spec.Cells)
            {
                var column = cell.NamedIndex >= 0 ? cell.NamedIndex : FirstFree(grid[rowIndex], rowIndex, vertical);
                if (column < 0 || column >= Columns.Count)
                {
                    if (FailRow($"行 `Line {spec.Sequence}` 的单元格数超过列数 {Columns.Count}", spec.Line))
                    {
                        return false;
                    }

                    return true;
                }

                if (grid[rowIndex][column] is not null)
                {
                    if (FailRow($"行 `Line {spec.Sequence}` 对第 {column + 1} 列写了两次", spec.Line))
                    {
                        return false;
                    }

                    return true;
                }

                var master = new TableCellData { RawText = cell.Content };
                grid[rowIndex][column] = master;
                if (!ApplySpan(cell, master, rowIndex, column, grid, vertical, rowCount, section, spec))
                {
                    return false;
                }
            }

            return true;
        }

        private bool ApplySpan(
            CellSpec cell,
            TableCellData master,
            int rowIndex,
            int column,
            TableCellData?[][] grid,
            Dictionary<(int Row, int Column), TableCellData> vertical,
            int rowCount,
            TableRowSection section,
            RowSpec spec)
        {
            if (cell.MergeKind == '^')
            {
                var span = cell.Span;
                if (column + span > Columns.Count)
                {
                    return !FailRow($"行 `Line {spec.Sequence}` 的 `^{span}` 越过表宽", spec.Line);
                }

                for (var c = column + 1; c < column + span; c++)
                {
                    if (grid[rowIndex][c] is not null)
                    {
                        return !FailRow($"行 `Line {spec.Sequence}` 的 `^{span}` 与已写的单元格重叠", spec.Line);
                    }

                    grid[rowIndex][c] = new TableCellData { IsCovered = true };
                }

                master.ColumnSpan = span;
                return true;
            }

            if (cell.MergeKind == 'v')
            {
                var span = cell.Span;
                if (section != TableRowSection.Body)
                {
                    return !FailRow($"行 `Line {spec.Sequence}`：`v` 只能用在表体区", spec.Line);
                }

                if (rowIndex + span > rowCount)
                {
                    return !FailRow($"行 `Line {spec.Sequence}` 的 `v{span}` 越出表体末行", spec.Line);
                }

                for (var r = rowIndex + 1; r < rowIndex + span; r++)
                {
                    if (grid[r][column] is not null)
                    {
                        return !FailRow($"行 `Line {spec.Sequence}` 的 `v{span}` 与下方已写的单元格重叠", spec.Line);
                    }

                    grid[r][column] = new TableCellData { IsCovered = true };
                    vertical[(r, column)] = master;
                }

                master.RowSpan = span;
                return true;
            }

            return true;
        }

        private static int FirstFree(TableCellData?[] row, int rowIndex, Dictionary<(int Row, int Column), TableCellData> vertical)
        {
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] is null && !vertical.ContainsKey((rowIndex, c)))
                {
                    return c;
                }
            }

            return -1;
        }

        /// <summary>把网格转成行模型，并做格数与类型校验（9.2.4 / 9.2.6）。</summary>
        private bool EmitRows(
            List<RowSpec> specs,
            TableCellData?[][] grid,
            TableRowSection section,
            TableModel model,
            Dictionary<(int Row, int Column), TableCellData> vertical)
        {
            for (var r = 0; r < specs.Count; r++)
            {
                var spec = specs[r];
                var row = new TableRowData { Section = section, Line = spec.Line, RowTitle = spec.Title };
                var filled = 0;
                var positionalOnly = true;
                foreach (var cell in spec.Cells)
                {
                    filled += Math.Max(1, cell.Span);
                    if (cell.NamedIndex >= 0)
                    {
                        positionalOnly = false;
                    }
                }

                for (var c = 0; c < Columns.Count; c++)
                {
                    row.Cells.Add(grid[r][c] ?? new TableCellData());
                }

                // 被上方 `vM` 占用的列在本行本就不写，期望格数相应减少（9.2.5）。
                var covered = vertical.Keys.Count(key => key.Row == r);
                if (!CheckCellCount(spec, filled, positionalOnly, Columns.Count - covered))
                {
                    return false;
                }

                if (!FillInlines(row, spec, section))
                {
                    return false;
                }

                AddRow(model, section, row);
            }

            return true;
        }

        private bool CheckCellCount(RowSpec spec, int filled, bool positionalOnly, int expected)
        {
            // 具名单元格允许跳列（9.2.3），因此只在"整行按位置写"时要求写满网格；
            // 位置单元格少写会静默错位，必须报错（9.2.4）。
            if (!positionalOnly || filled >= expected)
            {
                return true;
            }

            return !FailRow($"行 `Line {spec.Sequence}`：{filled} 格，应有 {expected} 格", spec.Line);
        }

        private bool FillInlines(TableRowData row, RowSpec spec, TableRowSection section)
        {
            foreach (var cell in row.Cells)
            {
                if (cell.IsCovered)
                {
                    continue;
                }

                var column = row.Cells.IndexOf(cell);
                var declared = column >= 0 && column < Columns.Count ? Columns[column] : null;
                if (declared?.NullToken is { Length: > 0 } token
                    && string.Equals(cell.RawText.Trim(), token, StringComparison.Ordinal))
                {
                    cell.RawText = string.Empty;
                    continue;
                }

                // 表头区只做列分组，格子是标题而不是取值，不参与列类型校验（9.2.2 / 9.2.6）。
                if (section != TableRowSection.Header && !ValidateType(cell, declared, spec))
                {
                    return false;
                }

                cell.Inlines.AddRange(InlineParser.Parse(cell.RawText, spec.Line, 1, _options, _diagnostics));
            }

            return true;
        }

        /// <summary>十进制取值：允许带百分号（`25%`）与千分位逗号，数值部分须可解析（9.2.6）。</summary>
        private static bool IsDecimal(string text)
        {
            var body = text.EndsWith('%') ? text[..^1] : text;
            return double.TryParse(body, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out _);
        }

        private bool ValidateType(TableCellData cell, TableColumn? column, RowSpec spec)
        {
            if (column is null || column.ValueType == "Text" || cell.RawText.Trim().Length == 0)
            {
                return true;
            }

            var text = cell.RawText.Trim();
            var ok = column.ValueType switch
            {
                "Integer" => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
                "Decimal" => IsDecimal(text),
                "Date" => DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                "Boolean" => text is "true" or "false",
                _ => true,
            };

            if (ok)
            {
                return true;
            }

            var message = $"行 `Line {spec.Sequence}` 的「{Trim(text)}」不是列「{column.Name}」声明的 {column.ValueType}";
            if (_options.Strict)
            {
                _diagnostics.Error(PrtDiagnosticCodes.TableType, message, spec.Line, 1);
                Aborted = true;
                return false;
            }

            _diagnostics.Warn(PrtDiagnosticCodes.TableDeclaredWarning, message + "，已按文本呈现", spec.Line, 1);
            return true;
        }

        private static void AddRow(TableModel model, TableRowSection section, TableRowData row)
        {
            switch (section)
            {
                case TableRowSection.Header:
                    model.HeaderRows.Add(row);
                    break;
                case TableRowSection.Footer:
                    model.FooterRows.Add(row);
                    break;
                default:
                    model.BodyRows.Add(row);
                    break;
            }
        }

        private TableRowData BuildSyntheticHeader()
        {
            var row = new TableRowData { Section = TableRowSection.Header, Line = 1 };
            foreach (var column in Columns)
            {
                var cell = new TableCellData { RawText = column.Name };
                cell.Inlines.AddRange(InlineParser.Parse(column.Name, 1, 1, _options, _diagnostics));
                row.Cells.Add(cell);
            }

            return row;
        }

        // ── 切分与转义（9.2.3） ────────────────────────────────────────

        /// <summary>按未转义的 <c>::</c> 切分单元格；<c>\::</c> 解成字面 <c>::</c>。</summary>
        private static List<string> SplitCells(string body)
        {
            var cells = new List<string>();
            var builder = new StringBuilder();
            for (var i = 0; i < body.Length; i++)
            {
                var c = body[i];
                if (c == '\\' && i + 1 < body.Length && body[i + 1] == ':')
                {
                    builder.Append(':');
                    i++;
                    continue;
                }

                if (c == ':' && i + 1 < body.Length && body[i + 1] == ':')
                {
                    cells.Add(builder.ToString());
                    builder.Clear();
                    i++;
                    continue;
                }

                builder.Append(c);
            }

            if (builder.Length > 0 || cells.Count == 0)
            {
                cells.Add(builder.ToString());
            }

            return cells;
        }

        private static string Trim(string text)
        {
            var trimmed = text.Trim();
            return trimmed.Length <= 24 ? trimmed : trimmed[..24] + "…";
        }
    }
}
