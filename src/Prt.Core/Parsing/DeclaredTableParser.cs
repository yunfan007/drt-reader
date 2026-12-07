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
internal static class DeclaredTableParser
{
    /// <summary>内容末尾的合并标记：<c>^</c>/<c>v</c> 加可选数字，与内容之间至少一个空白（9.2.5）。</summary>
    private static readonly Regex MergeSuffix = new(@"\s([\^v])(\d{1,3})$", RegexOptions.Compiled);

    private static readonly HashSet<string> ColumnTypes = new(StringComparer.Ordinal)
    {
        "Text", "Integer", "Decimal", "Date", "Boolean", "List", "Map", "Object", "Pointer",
    };

    /// <summary>块体是否以列声明开头（有任意一行以 <c>### </c> 起）。</summary>
    public static bool LooksDeclared(IReadOnlyList<(string Text, int Line)> rows)
    {
        foreach (var row in rows)
        {
            if (row.Text.TrimStart().StartsWith("### ", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>解析声明式表格；结构不成立时返回 <c>null</c>（调用方据此不渲染表格本体）。</summary>
    public static TableModel? Parse(
        IReadOnlyList<(string Text, int Line)> rows,
        PrtOptions options,
        DiagnosticBag diagnostics)
    {
        var state = new ParseState(options, diagnostics);
        var declared = state.ReadColumns(rows);
        if (state.Columns.Count == 0)
        {
            state.Fail("声明式表格缺少列声明：块体首部应至少有一行 `### 列名`", rows.Count > 0 ? rows[0].Line : 1);
            return null;
        }

        if (state.Aborted)
        {
            return null;
        }

        state.ReadRowSpecs(rows, declared);
        if (state.Aborted)
        {
            return null;
        }

        var model = state.Build();
        return model;
    }

    /// <summary>一张表在一次解析中的可变状态：列声明、行规格、诊断出口。</summary>
    private sealed class ParseState
    {
        private readonly PrtOptions _options;
        private readonly DiagnosticBag _diagnostics;

        public ParseState(PrtOptions options, DiagnosticBag diagnostics)
        {
            _options = options;
            _diagnostics = diagnostics;
        }

        public List<TableColumn> Columns { get; } = new();

        public List<RowSpec> Rows { get; } = new();

        /// <summary>整表不可用时置位（严格模式的结构错误）。</summary>
        public bool Aborted { get; private set; }

        public void Fail(string message, int line)
        {
            _diagnostics.Error(PrtDiagnosticCodes.TableDeclared, message, line, 1);
            Aborted = true;
        }

        /// <summary>行级问题：严格模式整表为错误，宽松模式记 <c>W_TABLE</c> 并跳过该行。</summary>
        /// <returns>是否应整表中止。</returns>
        public bool FailRow(string message, int line)
        {
            if (_options.Strict)
            {
                Fail(message, line);
                return true;
            }

            _diagnostics.Warn(PrtDiagnosticCodes.TableDeclaredWarning, message + "，已跳过该行", line, 1);
            return false;
        }

        // ── 列声明（9.2.1） ────────────────────────────────────────────

        public int ReadColumns(IReadOnlyList<(string Text, int Line)> rows)
        {
            var consumed = 0;
            foreach (var row in rows)
            {
                var text = row.Text.Trim();
                if (!text.StartsWith("### ", StringComparison.Ordinal))
                {
                    break;
                }

                consumed++;

                if (Columns.Count >= 64)
                {
                    Fail("声明式表格的列数不得超过 64 列", row.Line);
                    return consumed;
                }

                var column = ReadColumn(text[4..], row.Line);
                if (column is null)
                {
                    return consumed;
                }

                if (Columns.Exists(c => string.Equals(c.Name, column.Name, StringComparison.Ordinal)))
                {
                    Fail($"列名「{column.Name}」在表内重复（9.2.1 要求列名唯一）", row.Line);
                    return consumed;
                }

                Columns.Add(column);
            }

            return consumed;
        }

        private TableColumn? ReadColumn(string text, int line)
        {
            var parts = text.Split('|');
            var name = parts[0].Trim();
            if (name.Length == 0)
            {
                Fail("列名不得为空", line);
                return null;
            }

            if (name.IndexOfAny([' ', '\t', ':', '|']) >= 0 || name.StartsWith('#'))
            {
                Fail($"列名「{name}」不合法：不得含空白、冒号、竖线，也不得以 # 开头", line);
                return null;
            }

            var column = new TableColumn { Name = name };
            for (var i = 1; i < parts.Length; i++)
            {
                var attribute = parts[i].Trim();
                if (attribute.Length == 0)
                {
                    continue;
                }

                if (!ApplyColumnAttribute(column, attribute, line))
                {
                    return null;
                }
            }

            return column;
        }

        private bool ApplyColumnAttribute(TableColumn column, string attribute, int line)
        {
            var eq = attribute.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? attribute : attribute[..eq].Trim();
            var value = eq < 0 ? string.Empty : attribute[(eq + 1)..].Trim();

            switch (key)
            {
                case "type":
                    if (!ColumnTypes.Contains(value))
                    {
                        Fail($"列「{column.Name}」的 type 取值「{value}」非法", line);
                        return false;
                    }

                    column.ValueType = value;
                    return true;
                case "align":
                    var align = value switch
                    {
                        "start" => TableAlignment.Left,
                        "center" => TableAlignment.Center,
                        "end" => TableAlignment.Right,
                        _ => (TableAlignment?)null,
                    };
                    if (align is null)
                    {
                        Fail($"列「{column.Name}」的 align 取值「{value}」非法（只接受 start / center / end）", line);
                        return false;
                    }

                    column.Align = align;
                    return true;
                case "width":
                    if (!IsValidWidth(value))
                    {
                        Fail($"列「{column.Name}」的 width 取值「{value}」非法", line);
                        return false;
                    }

                    column.Width = value;
                    return true;
                case "null":
                    if (value.Length == 0 || value.Any(char.IsWhiteSpace))
                    {
                        Fail($"列「{column.Name}」的 null 记号不得为空或含空白", line);
                        return false;
                    }

                    column.NullToken = value;
                    return true;
                default:
                    Fail($"列「{column.Name}」出现未知属性「{key}」", line);
                    return false;
            }
        }

        private static bool IsValidWidth(string value)
        {
            if (string.Equals(value, "auto", StringComparison.Ordinal))
            {
                return true;
            }

            return value.EndsWith('%')
                && int.TryParse(value[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var percent)
                && percent is >= 1 and <= 100;
        }

        // ── 行区与行（9.2.2） ──────────────────────────────────────────

        public void ReadRowSpecs(IReadOnlyList<(string Text, int Line)> rows, int skip)
        {
            var section = (TableRowSection)(-1);
            var seenSections = new HashSet<TableRowSection>();
            var sequence = 0;
            RowSpec? last = null;

            for (var index = skip; index < rows.Count; index++)
            {
                var row = rows[index];
                var text = row.Text.Trim();
                if (text.Length == 0)
                {
                    continue;
                }

                if (text.StartsWith("### ", StringComparison.Ordinal))
                {
                    Fail("列声明必须全部位于第一个行块之前（9.2.1）", row.Line);
                    return;
                }

                if (TryReadSectionMarker(text, out var marker))
                {
                    if (!SwitchSection(marker, ref section, seenSections, row.Line))
                    {
                        return;
                    }

                    sequence = 0;
                    last = null;
                    continue;
                }

                var effective = (int)section < 0 ? TableRowSection.Body : section;
                if (TryReadRowLine(text, effective, sequence, row.Line, out var spec))
                {
                    Rows.Add(spec!);
                    sequence = spec!.Sequence;
                    last = spec;
                    continue;
                }

                if (last is not null && !text.StartsWith("::", StringComparison.Ordinal))
                {
                    // 续行：并入该行最后一个单元格（9.2.2），保留换行。
                    last.AppendContinuation(row.Text);
                    continue;
                }

                FailRow($"无法识别的表格行「{Trim(text)}」", row.Line);
                if (Aborted)
                {
                    return;
                }
            }
        }

        private static bool TryReadSectionMarker(string text, out TableRowSection section)
        {
            section = text switch
            {
                "::header" => TableRowSection.Header,
                "::body" => TableRowSection.Body,
                "::footer" => TableRowSection.Footer,
                _ => (TableRowSection)(-1),
            };
            return (int)section >= 0;
        }

        private bool SwitchSection(
            TableRowSection target,
            ref TableRowSection current,
            HashSet<TableRowSection> seen,
            int line)
        {
            if (!seen.Add(target))
            {
                Fail($"行区 {Marker(target)} 重复出现（每个行区至多一次）", line);
                return false;
            }

            if ((int)current >= 0 && (int)target < (int)current)
            {
                Fail($"行区顺序错误：{Marker(target)} 不得出现在 {Marker(current)} 之后", line);
                return false;
            }

            current = target;
            return true;
        }

        private static string Marker(TableRowSection section) => section switch
        {
            TableRowSection.Header => "::header",
            TableRowSection.Footer => "::footer",
            _ => "::body",
        };

        private bool TryReadRowLine(
            string text,
            TableRowSection section,
            int previousSequence,
            int line,
            out RowSpec? spec)
        {
            spec = null;
            if (!text.StartsWith("Line", StringComparison.Ordinal))
            {
                return false;
            }

            var after = text[4..];
            if (after.Length == 0 || !char.IsWhiteSpace(after[0]))
            {
                return false;
            }

            var body = after.TrimStart();
            var digits = 0;
            while (digits < body.Length && char.IsAsciiDigit(body[digits]))
            {
                digits++;
            }

            if (digits == 0)
            {
                FailRow("行标记 `Line` 之后应跟十进制序号", line);
                return false;
            }

            var sequence = int.Parse(body[..digits], CultureInfo.InvariantCulture);
            spec = new RowSpec
            {
                Line = line,
                Section = section,
                Sequence = sequence,
            };

            var rest = body[digits..];
            var firstCell = rest.IndexOf("::", StringComparison.Ordinal);
            var titlePart = firstCell < 0 ? rest : rest[..firstCell];
            spec.Title = titlePart.Trim();
            if (sequence != previousSequence + 1)
            {
                if (FailRow($"行序号不连续：`Line {sequence}` 应为 `Line {previousSequence + 1}`", line))
                {
                    return true;
                }

                spec = null;
                return true;
            }

            if (firstCell >= 0)
            {
                ReadCells(rest[(firstCell + 2)..], spec, line);
            }

            return true;
        }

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

    /// <summary>一行 <c>Line</c> 的规格：行区、序号、行标题与单元格序列。</summary>
    private sealed class RowSpec
    {
        public int Line { get; init; }

        public TableRowSection Section { get; init; }

        public int Sequence { get; init; }

        public string Title { get; set; } = string.Empty;

        public List<CellSpec> Cells { get; } = new();

        /// <summary>把续行并进最后一个单元格（保留换行）。</summary>
        public void AppendContinuation(string text)
        {
            if (Cells.Count == 0)
            {
                Cells.Add(new CellSpec { Content = text.Trim() });
                return;
            }

            var last = Cells[^1];
            last.Content = last.Content.Length == 0 ? text.Trim() : last.Content + "\n" + text.Trim();
        }
    }

    /// <summary>一个单元格的规格：内容、是否具名、合并标记。</summary>
    private sealed class CellSpec
    {
        public string Content { get; set; } = string.Empty;

        public int NamedIndex { get; set; } = -1;

        public char MergeKind { get; set; }

        public int Span { get; set; } = 1;

        public static CellSpec? Parse(string raw)
        {
            var trimmed = raw.Trim();
            var spec = new CellSpec();
            if (trimmed.Length == 0)
            {
                return spec;
            }

            var match = MergeSuffix.Match(trimmed);
            if (match.Success)
            {
                spec.MergeKind = match.Groups[1].Value[0];
                spec.Span = match.Groups[2].Success
                    ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
                    : 2;
                if (spec.Span < 2)
                {
                    spec.MergeKind = '\0';
                    spec.Span = 1;
                }

                trimmed = trimmed[..match.Index].TrimEnd();
            }

            spec.Content = Unescape(trimmed);
            return spec;
        }

        /// <summary>解 <c>\::</c> / <c>\^</c> / <c>\v</c> / <c>\\</c>（5.3）；其余反斜杠原样保留。</summary>
        private static string Unescape(string text)
        {
            if (!text.Contains('\\', StringComparison.Ordinal))
            {
                return text;
            }

            var builder = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\\' && i + 1 < text.Length && text[i + 1] is ':' or '^' or 'v' or '\\')
                {
                    builder.Append(text[i + 1]);
                    i++;
                    continue;
                }

                builder.Append(c);
            }

            return builder.ToString();
        }
    }
}






