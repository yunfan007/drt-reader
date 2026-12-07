using System.Collections.Generic;
using System.Text;

namespace Prt.Core.Text;

/// <summary>
/// 中文文本格式检查器。扫描文档中的中文文本，找出不符合《中文排版需求》与
/// GB/T 15834 标点符号用法的格式问题，并给出可一键纠正的建议。
/// <para>
/// 检查范围为普通段落文本；代码围栏（`::: code` / `::: equation` 等）、行内代码（`...`）
/// 与数学公式内部不作格式检查，避免误改技术内容。
/// </para>
/// </summary>
public sealed class ChineseTextFormatChecker
{
    // 中文字符范围（CJK 统一表意文字及扩展区）。
    private static bool IsChinese(char c)
        => c is >= '\u4e00' and <= '\u9fff'
           or >= '\u3400' and <= '\u4dbf'
           or >= '\uf900' and <= '\ufaff';

    // 英文字母。
    private static bool IsLatinLetter(char c)
        => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    // 阿拉伯数字。
    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    // 中文字符或全角标点（宽字符）。
    private static bool IsFullwidthChar(char c)
        => IsChinese(c) || IsChinesePunctuation(c);

    // 中文标点符号（单字符）。多字符标点（如“——”）在 Check 中单独处理。
    private static bool IsChinesePunctuation(char c)
        => c is '，' or '。' or '！' or '？' or '；' or '：' or '「' or '」' or '『' or '』'
           or '（' or '）' or '〔' or '〕' or '【' or '】' or '…' or '、' or '〝' or '〞'
           or '“' or '”' or '‘' or '’' or '《' or '》' or '／' or '·';

    // 英文标点符号。
    private static bool IsEnglishPunctuation(char c)
        => c is ',' or '.' or '!' or '?' or ';' or ':' or '(' or ')' or '[' or ']'
           or '{' or '}' or '"' or '\'' or '-' or '/' or '\\' or '@' or '#' or '$'
           or '%' or '^' or '&' or '*' or '_' or '+' or '=' or '~' or '`' or '<'
           or '>' or '|';

    // 英文句末标点。
    private static bool IsEnglishSentenceEnd(char c) => c is '.' or '!' or '?';

    /// <summary>
    /// 检查指定文本中的中文格式问题。
    /// </summary>
    /// <param name="text">要检查的文本（已按行切分的单行，或整篇文本）。</param>
    /// <param name="lineOffset">行号偏移（用于多行文本时的绝对行号）。</param>
    /// <param name="columnOffset">列号偏移。</param>
    /// <param name="offsetOffset">字符偏移基数（用于整篇文本扫描时的绝对偏移）。</param>
    /// <returns>发现的全部格式问题，按出现顺序排列。</returns>
    public static List<ChineseTextFormatIssue> Check(
        string text,
        int lineOffset = 0,
        int columnOffset = 0,
        int offsetOffset = 0)
    {
        var issues = new List<ChineseTextFormatIssue>();
        if (string.IsNullOrEmpty(text))
        {
            return issues;
        }

        // 逐字符扫描，识别并跳过不应检查的区域（行内代码 `...`）。
        var i = 0;
        while (i < text.Length)
        {
            // 行内代码：`...` —— 内部不做格式检查。
            if (text[i] == '`')
            {
                var end = text.IndexOf('`', i + 1);
                if (end < 0)
                {
                    break;
                }

                i = end + 1;
                continue;
            }

            CheckMissingSpaceBetweenChineseAndEnglish(text, i, issues, lineOffset, columnOffset, offsetOffset);
            CheckEnglishPunctuationInChineseText(text, i, issues, lineOffset, columnOffset, offsetOffset);
            CheckMissingSpaceBeforePercent(text, i, issues, lineOffset, columnOffset, offsetOffset);
            CheckEllipsis(text, i, issues, lineOffset, columnOffset, offsetOffset);
            if (ConsumeDash(text, i, issues, lineOffset, columnOffset, offsetOffset))
            {
                i += 2;   // "--" 已整体处理，跳过第二个 '-'
                continue;
            }

            i++;
        }

        return issues;
    }

    /// <summary>规则：中英文之间缺少空格。</summary>
    private static void CheckMissingSpaceBetweenChineseAndEnglish(
        string text, int i, List<ChineseTextFormatIssue> issues,
        int lineOffset, int columnOffset, int offsetOffset)
    {
        if (i + 1 >= text.Length)
        {
            return;
        }

        var c = text[i];
        var next = text[i + 1];
        var needSpace = (IsChinese(c) && (IsLatinLetter(next) || IsDigit(next)))
                       || ((IsLatinLetter(c) || IsDigit(c)) && IsChinese(next));
        if (!needSpace || next == ' ')
        {
            return;
        }

        issues.Add(new ChineseTextFormatIssue(
            ChineseFormatIssueType.MissingSpaceBetweenChineseAndEnglish,
            lineOffset + 1, columnOffset + i + 1,
            offsetOffset + i, 1,
            c.ToString(), c + " ",
            $"中英文之间应加空格：'{c}' 与 '{next}' 之间缺少空格",
            autoCorrectable: true));
    }

    /// <summary>规则：英文标点在中文文本中应改为中文标点（中文字符上下文）。</summary>
    private static void CheckEnglishPunctuationInChineseText(
        string text, int i, List<ChineseTextFormatIssue> issues,
        int lineOffset, int columnOffset, int offsetOffset)
    {
        var c = text[i];
        if (!IsEnglishPunctuation(c) || !IsInChineseContext(text, i))
        {
            return;
        }

        var chinese = MapToChinesePunctuation(c);
        if (chinese is null)
        {
            return;
        }

        issues.Add(new ChineseTextFormatIssue(
            ChineseFormatIssueType.EnglishPunctuationInChineseText,
            lineOffset + 1, columnOffset + i + 1,
            offsetOffset + i, 1,
            c.ToString(), chinese,
            $"中文文本中应使用中文标点：'{c}' 建议改为 '{chinese}'",
            autoCorrectable: true));
    }

    /// <summary>规则：百分号前缺少空格（数字与 % 之间）。</summary>
    private static void CheckMissingSpaceBeforePercent(
        string text, int i, List<ChineseTextFormatIssue> issues,
        int lineOffset, int columnOffset, int offsetOffset)
    {
        if (text[i] != '%' || i <= 0 || !IsDigit(text[i - 1]))
        {
            return;
        }

        issues.Add(new ChineseTextFormatIssue(
            ChineseFormatIssueType.MissingSpaceBeforePercentOrUnit,
            lineOffset + 1, columnOffset + i,
            offsetOffset + i, 1,
            "%", " %",
            "百分号前应加空格",
            autoCorrectable: true));
    }

    /// <summary>规则：英文省略号 "..." 应为中文 "……"。</summary>
    private static void CheckEllipsis(
        string text, int i, List<ChineseTextFormatIssue> issues,
        int lineOffset, int columnOffset, int offsetOffset)
    {
        if (text[i] != '.' || i + 2 >= text.Length || text[i + 1] != '.' || text[i + 2] != '.')
        {
            return;
        }

        if (IsInsideCodeOrMath(Segment(text, i, i + 4)))
        {
            return;
        }

        issues.Add(new ChineseTextFormatIssue(
            ChineseFormatIssueType.EllipsisShouldBeChinese,
            lineOffset + 1, columnOffset + i + 1,
            offsetOffset + i, 3,
            "...", "……",
            "省略号应使用中文六点省略号",
            autoCorrectable: true));
    }

    /// <summary>
    /// 规则：英文破折号 "--" 或孤立单 "-" 应为中文 "——"。
    /// 返回 true 表示已把 "--" 整体处理掉（调用方需跳过两个字符）。
    /// </summary>
    private static bool ConsumeDash(
        string text, int i, List<ChineseTextFormatIssue> issues,
        int lineOffset, int columnOffset, int offsetOffset)
    {
        var c = text[i];
        if (c == '-' && i + 1 < text.Length && text[i + 1] == '-')
        {
            if (!IsInsideCodeOrMath(Segment(text, i, i + 4)))
            {
                issues.Add(new ChineseTextFormatIssue(
                    ChineseFormatIssueType.DashShouldBeChinese,
                    lineOffset + 1, columnOffset + i + 1,
                    offsetOffset + i, 2,
                    "--", "——",
                    "破折号应使用中文破折号",
                    autoCorrectable: true));
                return true;
            }

            return false;
        }

        if (c == '-' && !IsLatinLetter(text, i - 1) && !IsLatinLetter(text, i + 1))
        {
            if (!IsInsideCodeOrMath(Segment(text, i, i + 3)))
            {
                issues.Add(new ChineseTextFormatIssue(
                    ChineseFormatIssueType.DashShouldBeChinese,
                    lineOffset + 1, columnOffset + i + 1,
                    offsetOffset + i, 1,
                    "-", "——",
                    "短横线建议改为中文破折号",
                    autoCorrectable: true));
            }
        }

        return false;
    }

    /// <summary>
    /// 取 index 附近的一段文本供「是否在代码/公式内」判断。
    /// 语义与原先的 <c>Substring(Math.Max(0, index - 1), Math.Min(text.Length, end))</c> 一致，
    /// 只是在行尾处把长度夹到剩余字符数——原写法在行尾会越界抛 <see cref="System.ArgumentOutOfRangeException"/>。
    /// </summary>
    private static string Segment(string text, int index, int end)
    {
        var start = System.Math.Max(0, index - 1);
        var length = System.Math.Min(System.Math.Min(text.Length, end), text.Length - start);
        return text.Substring(start, System.Math.Max(0, length));
    }

    /// <summary>判断字符是否位于中文语境中（前后均有中文字符）。</summary>
    private static bool IsInChineseContext(string text, int index)
    {
        var before = index > 0 ? IsChinese(text[index - 1]) : false;
        var after = index + 1 < text.Length ? IsChinese(text[index + 1]) : false;
        return before || after;
    }

    /// <summary>把英文标点映射为对应的中文标点；无对应则返回 null。</summary>
    private static string? MapToChinesePunctuation(char c)
        => c switch
        {
            ',' => "，",
            '.' => "。",
            '!' => "！",
            '?' => "？",
            ';' => "；",
            ':' => "：",
            '(' => "（",
            ')' => "）",
            '"' => "“",
            '\'' => "‘",
            '-' => "—",
            '/' => "／",
            _ => null,
        };

    /// <summary>判断给定片段是否位于代码或数学公式内部（启发式：首尾有反引号或美元符号）。</summary>
    /// <remarks>用 Span 上的单字符查找，既避开区域敏感比较（CA1307）也无须禁用任何规则。</remarks>
    private static bool IsInsideCodeOrMath(string fragment)
        => fragment.AsSpan().Contains('`') || fragment.AsSpan().Contains('$');

    private static bool IsLatinLetter(string text, int index)
        => index >= 0 && index < text.Length && IsLatinLetter(text[index]);
}
