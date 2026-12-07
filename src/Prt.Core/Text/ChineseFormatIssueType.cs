namespace Prt.Core.Text;

/// <summary>
/// 中文文本格式问题类型（对应《中文排版需求》与 GB/T 15834 标点符号用法）。
/// </summary>
public enum ChineseFormatIssueType
{
    /// <summary>中英文之间缺少空格。</summary>
    MissingSpaceBetweenChineseAndEnglish,

    /// <summary>中文文本中使用了英文标点，应改为中文标点。</summary>
    EnglishPunctuationInChineseText,

    /// <summary>英文标点前后多了不应有的空格。</summary>
    UnwantedSpaceAroundEnglishPunctuation,

    /// <summary>百分号／度量单位前缺少空格。</summary>
    MissingSpaceBeforePercentOrUnit,

    /// <summary>省略号应为“……”（六点）而非英文 "..."。</summary>
    EllipsisShouldBeChinese,

    /// <summary>破折号应为“——”而不是 "--" 或 "-"。</summary>
    DashShouldBeChinese,

    /// <summary>引号嵌套使用错误：外层应为“”，内层应为‘’。</summary>
    QuotationNestingError,

    /// <summary>全角字符应为半角（或反之）。</summary>
    FullwidthHalfwidthMismatch,

    /// <summary>其它中文文本格式问题。</summary>
    Other,
}
