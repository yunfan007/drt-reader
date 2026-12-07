using System.Text;

namespace Prt.Core.Text;

/// <summary>
/// 中文文本格式纠正器。根据 <see cref="ChineseTextFormatChecker"/> 发现的问题，
/// 把文本中可自动纠错的片段替换为建议修正文本，生成纠正后的完整文本。
/// <para>
/// 纠正按字符偏移从后向前应用，避免前面的替换改变后面片段的偏移。
/// 不可自动纠错的问题（如需人工判断的引号嵌套）会被跳过。
/// </para>
/// </summary>
public sealed class ChineseTextFormatCorrector
{
    /// <summary>
    /// 应用可自动纠正的问题，返回纠正后的文本。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <param name="issues">检查器发现的问题列表。</param>
    /// <returns>纠正后的文本；若没有可纠正的问题，返回原文本。</returns>
    public static string Correct(string text, IReadOnlyList<ChineseTextFormatIssue> issues)
    {
        if (string.IsNullOrEmpty(text) || issues.Count == 0)
        {
            return text;
        }

        // 只处理可自动纠错的问题，并按偏移降序排列，从后向前替换。
        var correctable = new List<ChineseTextFormatIssue>();
        foreach (var issue in issues)
        {
            if (issue.AutoCorrectable)
            {
                correctable.Add(issue);
            }
        }

        if (correctable.Count == 0)
        {
            return text;
        }

        correctable.Sort((a, b) => b.Offset.CompareTo(a.Offset));

        var sb = new StringBuilder(text);
        foreach (var issue in correctable)
        {
            // 再次校验：偏移与长度必须在当前字符串范围内，且原文本片段应与记录一致。
            if (issue.Offset < 0 || issue.Offset + issue.Length > sb.Length)
            {
                continue;
            }
            var current = sb.ToString(issue.Offset, issue.Length);
            if (!current.Equals(issue.Original, System.StringComparison.Ordinal))
            {
                // 原文已变（之前的替换影响了本片段），跳过，避免错误修改。
                continue;
            }

            sb.Remove(issue.Offset, issue.Length);
            sb.Insert(issue.Offset, issue.Suggested);
        }

        return sb.ToString();
    }
}
