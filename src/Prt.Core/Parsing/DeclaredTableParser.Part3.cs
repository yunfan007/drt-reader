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
                    && int.TryParse(match.Groups[2].Value, NumberStyles.None,
                        CultureInfo.InvariantCulture, out var span)
                    ? span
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
