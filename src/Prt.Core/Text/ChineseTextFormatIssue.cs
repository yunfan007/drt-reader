using System.Text;

namespace Prt.Core.Text;

/// <summary>
/// 一条中文文本格式问题。包含问题位置、原文本与建议修正文本，
/// 供诊断面板展示与一键纠正使用。
/// </summary>
public sealed class ChineseTextFormatIssue
{
    public ChineseTextFormatIssue(
        ChineseFormatIssueType type,
        int line,
        int column,
        int offset,
        int length,
        string original,
        string suggested,
        string description,
        bool autoCorrectable)
    {
        Type = type;
        Line = line;
        Column = column;
        Offset = offset;
        Length = length;
        Original = original;
        Suggested = suggested;
        Description = description;
        AutoCorrectable = autoCorrectable;
    }

    /// <summary>问题类型。</summary>
    public ChineseFormatIssueType Type { get; }

    /// <summary>行号（从 1 起）。</summary>
    public int Line { get; }

    /// <summary>列号（从 1 起）。</summary>
    public int Column { get; }

    /// <summary>在整篇文本中的字符偏移（从 0 起）。</summary>
    public int Offset { get; }

    /// <summary>问题片段长度。</summary>
    public int Length { get; }

    /// <summary>原始错误片段。</summary>
    public string Original { get; }

    /// <summary>建议修正后的片段。</summary>
    public string Suggested { get; }

    /// <summary>人类可读的问题描述。</summary>
    public string Description { get; }

    /// <summary>是否支持一键自动纠正。</summary>
    public bool AutoCorrectable { get; }

    public override string ToString()
        => $"{Line}:{Column} [{Type}] {Description}（原文：{Original} → 建议：{Suggested}）";
}
