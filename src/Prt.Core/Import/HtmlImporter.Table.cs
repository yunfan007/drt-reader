using System.Globalization;
using System.Text;

namespace Prt.Core.Import;

public static partial class HtmlImporter
{
    private sealed partial class PrtWriter
    {
        /// <summary>表格单元格的原始采集结果（含 HTML 合并属性）。</summary>
        private sealed class TableInputCell
        {
            public string Text { get; init; } = string.Empty;
            public int ColSpan { get; init; } = 1;
            public int RowSpan { get; init; } = 1;
        }

        /// <summary>读取 colspan / rowspan：非法值或 0 回退 1，超过 64 截断，避免异常输入撑爆网格。</summary>
        private static int ReadSpan(string rawTag, string name)
        {
            var raw = Attr(rawTag, name).Trim();
            if (raw.Length == 0
                || !int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || value < 2)
            {
                return 1;
            }

            return Math.Min(value, 64);
        }

        /// <summary>把 HTML 表格转换为管道表；跨列 / 跨行用 `++` / `^^` 标记，保留合并关系。</summary>
        private void FlushTable()
        {
            if (_tableRows.Count == 0)
            {
                return;
            }

            var rows = _tableRows.Count;
            var columns = ColumnBound(rows);
            var occupied = new bool[rows, columns];
            var placed = new TableInputCell?[rows, columns];
            var spans = new (int Col, int Row)[rows, columns];
            for (var r = 0; r < rows; r++)
            {
                PlaceRow(r, rows, columns, occupied, placed, spans);
            }

            var grid = new string[rows, columns];
            WriteGrid(grid, rows, columns, placed, spans);
            var builder = new StringBuilder();
            for (var r = 0; r < rows; r++)
            {
                builder.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, columns).Select(c => grid[r, c])))
                    .Append(" |\n");
                if (r == 0)
                {
                    builder.Append('|').Append(string.Concat(Enumerable.Repeat(" :-- |", columns))).Append('\n');
                }
            }

            Commit(builder.ToString().TrimEnd('\n'));
            _tableRows.Clear();
        }

        private int ColumnBound(int rows)
        {
            var bound = 1;
            for (var r = 0; r < rows; r++)
            {
                var sum = 0;
                foreach (var cell in _tableRows[r])
                {
                    sum += Math.Max(1, cell.ColSpan);
                }

                bound = Math.Max(bound, sum);
            }

            return Math.Min(bound, 256);
        }

        private void PlaceRow(
            int r,
            int rows,
            int columns,
            bool[,] occupied,
            TableInputCell?[,] placed,
            (int Col, int Row)[,] spans)
        {
            var col = 0;
            foreach (var cell in _tableRows[r])
            {
                while (col < columns && occupied[r, col])
                {
                    col++;
                }

                if (col >= columns)
                {
                    break;
                }

                var colSpan = 1;
                while (colSpan < cell.ColSpan && col + colSpan < columns && !occupied[r, col + colSpan])
                {
                    colSpan++;
                }

                // 首行会被写成表头，DRT 禁止表头合并跨进表体，故首行跨行截为 1。
                var maxRows = r == 0 ? 1 : rows - r;
                var rowSpan = 1;
                while (rowSpan < cell.RowSpan && rowSpan < maxRows && RangeFree(occupied, r + rowSpan, col, colSpan))
                {
                    rowSpan++;
                }

                placed[r, col] = cell;
                spans[r, col] = (colSpan, rowSpan);
                for (var rr = r; rr < r + rowSpan; rr++)
                {
                    for (var cc = col; cc < col + colSpan; cc++)
                    {
                        occupied[rr, cc] = true;
                    }
                }

                col += colSpan;
            }
        }

        private static bool RangeFree(bool[,] occupied, int row, int col, int colSpan)
        {
            for (var c = col; c < col + colSpan; c++)
            {
                if (occupied[row, c])
                {
                    return false;
                }
            }

            return true;
        }

        private static void WriteGrid(
            string[,] grid,
            int rows,
            int columns,
            TableInputCell?[,] placed,
            (int Col, int Row)[,] spans)
        {
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < columns; c++)
                {
                    grid[r, c] = string.Empty;
                }
            }

            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < columns; c++)
                {
                    if (placed[r, c] is not { } cell)
                    {
                        continue;
                    }

                    var (colSpan, rowSpan) = spans[r, c];
                    grid[r, c] = EscapeCell(cell.Text);
                    for (var cc = c + 1; cc < c + colSpan; cc++)
                    {
                        grid[r, cc] = "++";
                    }

                    for (var rr = r + 1; rr < r + rowSpan; rr++)
                    {
                        grid[rr, c] = "^^";
                    }
                }
            }
        }

        private static string EscapeCell(string text) =>
            text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
    }
}