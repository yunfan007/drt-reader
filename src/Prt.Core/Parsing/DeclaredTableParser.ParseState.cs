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

            if (!int.TryParse(body.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
            {
                FailRow("行号超出可表示范围", line);
                return false;
            }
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

    }
}
