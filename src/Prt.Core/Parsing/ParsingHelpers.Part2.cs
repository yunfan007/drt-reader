using System.Globalization;
using System.Text;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 解析辅助工具：围栏识别、参数解析、保留符号与转义、受控取值解析。
/// 对应《PRT 标准》6.2（保留符号）、6.3（转义）、8.1（围栏语法）、12.1（受控取值）。
/// </summary>
internal static partial class ParsingHelpers
{
    public static bool TryParseNumberingStyle(string? text, out NumberingStyle style)
    {
        style = NumberingStyle.Mixed;
        switch (text?.Trim().ToLowerInvariant())
        {
            case "mixed": style = NumberingStyle.Mixed; return true;
            case "cn": style = NumberingStyle.Cn; return true;
            case "arabic": style = NumberingStyle.Arabic; return true;
            case "roman": style = NumberingStyle.Roman; return true;
            case "none": style = NumberingStyle.None; return true;
            default: return false;
        }
    }

    /// <summary>解析布尔参数（标准 8.1：布尔值统一用 true/false）。</summary>
    public static bool TryParseBoolean(string? text, out bool value)
    {
        value = false;
        switch (text?.Trim().ToLowerInvariant())
        {
            case "true": value = true; return true;
            case "false": value = false; return true;
            default: return false;
        }
    }

    /// <summary>语义块类型名映射（标准 8.3）。</summary>
    public static bool TryParseSemanticKind(string typeName, out SemanticKind kind)
    {
        switch (typeName)
        {
            case "note": kind = SemanticKind.Note; return true;
            case "warning": kind = SemanticKind.Warning; return true;
            case "danger": kind = SemanticKind.Danger; return true;
            case "attention": kind = SemanticKind.Attention; return true;
            case "example": kind = SemanticKind.Example; return true;
            case "definition": kind = SemanticKind.Definition; return true;
            case "quote": kind = SemanticKind.Quote; return true;
            case "comment": kind = SemanticKind.Comment; return true;
            case "info": kind = SemanticKind.Info; return true;
            case "tip": kind = SemanticKind.Tip; return true;
            case "result": kind = SemanticKind.Result; return true;
            // `task` 与 `todo` 为同一类型的两个别名（标准 8.3）。
            case "task": case "todo": kind = SemanticKind.Task; return true;
            default: kind = SemanticKind.Note; return false;
        }
    }

    /// <summary>
    /// 判断是否为表格分隔行（标准 10.1）。形如 `| :--- | ---: | :---: |`，
    /// 每个单元格由可选冒号与至少一个短横线组成。
    /// </summary>
    public static bool IsTableSeparatorRow(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || (!trimmed.Contains('-', StringComparison.Ordinal) && !trimmed.Contains('=', StringComparison.Ordinal)))
        {
            return false;
        }

        var cells = SplitTableRow(line);
        if (cells.Count == 0)
        {
            return false;
        }

        foreach (var cell in cells)
        {
            var c = cell.Trim();
            if (c.Length == 0)
            {
                return false;
            }
            var start = 0;
            var end = c.Length;
            if (c[0] == ':')
            {
                start++;
            }
            if (end > start && c[end - 1] == ':')
            {
                end--;
            }
            if (end - start < 1)
            {
                return false;
            }
            for (var i = start; i < end; i++)
            {
                if (c[i] != '-')
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>切分管道表的一行，尊重 `\|` 转义（标准 10.1 / 6.3）。</summary>
    public static List<string> SplitTableRow(string line)
    {
        var cells = new List<string>();
        var trimmed = line.Trim();

        // 去掉首尾可选的竖线。
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }
        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        var sb = new StringBuilder();
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (c == '\\' && i + 1 < trimmed.Length && trimmed[i + 1] == '|')
            {
                sb.Append("\\|"); // 保留转义序列，交由行内解析器处理
                i++;
                continue;
            }
            if (c == '|')
            {
                cells.Add(sb.ToString());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        cells.Add(sb.ToString());
        return cells;
    }

    /// <summary>管道表一格里的一段：原始文本 + 它在**该行文本内**的字符区间。</summary>
    /// <param name="Text">该格原始文本（未 trim，与 <see cref="SplitTableRow"/> 的切分结果一致）。</param>
    /// <param name="Start">起点（相对传入的行文本）。</param>
    /// <param name="Length">长度。</param>
    public readonly record struct TableCellSegment(string Text, int Start, int Length)
    {
        /// <summary>结束下标（不含）。</summary>
        public int End => Start + Length;
    }

    /// <summary>
    /// 切分管道表的一行，**并给出每格在行内的字符区间**（标准 10.1 / 6.3，尊重 `\|` 转义）。
    /// <para>
    /// 与 <see cref="SplitTableRow"/> 的分段结果逐字一致（同一个状态机），区别只是多带回偏移。
    /// 写入侧要改"源码里的某一格"必须知道区间——这正是"段数 == 列数由映射层保证"的落地方式：
    /// 有了每格的区间，App 就不必再用自己的切分器现场反推，也能判断"模型格 ↔ 源码分段"是否真的一一对应。
    /// </para>
    /// </summary>
    public static List<TableCellSegment> SplitTableRowWithSpans(string line)
    {
        var segments = new List<TableCellSegment>();

        // 与 SplitTableRow 相同：先去掉首尾空白与首尾可选竖线，再按 `|` 切（`\|` 不切）。
        var contentStart = 0;
        while (contentStart < line.Length && char.IsWhiteSpace(line[contentStart]))
        {
            contentStart++;
        }

        var contentEnd = line.Length;
        while (contentEnd > contentStart && char.IsWhiteSpace(line[contentEnd - 1]))
        {
            contentEnd--;
        }

        if (contentStart < contentEnd && line[contentStart] == '|')
        {
            contentStart++;
        }

        if (contentEnd > contentStart && line[contentEnd - 1] == '|')
        {
            contentEnd--;
        }

        var cellStart = contentStart;
        for (var i = contentStart; i < contentEnd; i++)
        {
            var c = line[i];
            if (c == '\\' && i + 1 < contentEnd && line[i + 1] == '|')
            {
                i++;   // 转义竖线：留在格里，交给行内解析器
                continue;
            }

            if (c == '|')
            {
                segments.Add(new TableCellSegment(line[cellStart..i], cellStart, i - cellStart));
                cellStart = i + 1;
            }
        }

        segments.Add(new TableCellSegment(line[cellStart..contentEnd], cellStart, contentEnd - cellStart));
        return segments;
    }

    /// <summary>由分隔行推导各列对齐方式。</summary>
    public static List<TableAlignment?> ParseAlignments(IReadOnlyList<string> separatorCells)
    {
        var result = new List<TableAlignment?>();
        foreach (var cell in separatorCells)
        {
            var c = cell.Trim();
            var left = c.StartsWith(':');
            var right = c.EndsWith(':') && c.Length > 1;
            if (left && right)
            {
                result.Add(TableAlignment.Center);
            }
            else if (right)
            {
                result.Add(TableAlignment.Right);
            }
            else if (left)
            {
                result.Add(TableAlignment.Left);
            }
            else
            {
                result.Add(null);
            }
        }
        return result;
    }

    /// <summary>
    /// 处理转义（标准 6.3）。返回去除转义后的字面文本。
    /// 该函数用于「非行内解析」场合（如 refs 行、参数值），行内解析另有内联处理。
    /// </summary>
    public static string Unescape(string text)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length)
            {
                var next = text[i + 1];
                if (next == '\\')
                {
                    sb.Append('\\');
                    i++;
                    continue;
                }
                if (ReservedSymbols.Contains(next))
                {
                    sb.Append(next);
                    i++;
                    continue;
                }
                // 非保留符号：输出字面反斜杠并保留该字符。
                sb.Append('\\');
                continue;
            }
            if (c == '\\')
            {
                sb.Append('\\');
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// 解析 meta.date（标准 8.1）：只接受固定位数的公历日期 <c>YYYY-MM-DD</c>，
    /// 不得携带时刻、单位数月份或斜杠写法。
    /// </summary>
    public static bool TryParseMetaDate(string? text, out DateTime date)
    {
        date = default;
        if (text is null || text.Length != 10
            || !IsDigits(text, 0, 4) || text[4] != '-'
            || !IsDigits(text, 5, 2) || text[7] != '-'
            || !IsDigits(text, 8, 2))
        {
            return false;
        }

        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>判断字符串是否匹配固定位数日期时间文本 `YYYY-MM-DD[THH:MM[:SS]]`（标准 2.2）。</summary>
    public static bool IsDateShape(string text)
    {
        if (text.Length != 10 && text.Length != 16 && text.Length != 19)
        {
            return false;
        }
        return IsDigits(text, 0, 4) && text[4] == '-' && IsDigits(text, 5, 2) && text[7] == '-'
               && IsDigits(text, 8, 2)
               && (text.Length == 10 || (text[10] == 'T' && IsDigits(text, 11, 2) && text[13] == ':'
                   && IsDigits(text, 14, 2)
                   && (text.Length == 16 || (text[16] == ':' && IsDigits(text, 17, 2)))));
    }

    private static bool IsDigits(string text, int start, int count)
    {
        if (start + count > text.Length)
        {
            return false;
        }
        for (var i = start; i < start + count; i++)
        {
            if (text[i] is < '0' or > '9')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>是否为合法的变量名（标准 11.1）：字母开头，可含字母、数字、下划线。</summary>
    public static bool IsValidIdentifier(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }
        if (!char.IsLetter(name[0]) && name[0] != '_')
        {
            return false;
        }
        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>将诊断写入集合；严格模式下为错误、宽松模式下为警告。</summary>
    public static void Report(
        DiagnosticBag diagnostics,
        bool strict,
        string code,
        string message,
        int line,
        int column)
    {
        if (strict)
        {
            diagnostics.Error(code, message, line, column);
        }
        else
        {
            diagnostics.Warn(code, message, line, column);
        }
    }
}
