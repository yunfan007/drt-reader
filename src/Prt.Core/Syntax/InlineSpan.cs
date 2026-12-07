namespace Prt.Core.Syntax;

/// <summary>
/// 行内节点的源码区间（§5.1 映射层第 8 条）：
/// <see cref="StartOffset"/> 是节点在**被解析的行内文本**中的 0-based 偏移，
/// <see cref="Length"/> 是源码字符数。
/// <para>
/// 节点在源行中的绝对位置由 <see cref="PrtNode.Column"/>（1-based 列号）给出，
/// 且满足 <c>Column - 1 == 被解析文本起点在源行的偏移 + StartOffset</c>——
/// 对"整行解析"（段落）两者直接相等，对"内容子串解析"（标题 / 列表项 / 单元格）
/// 由调用方用与解析时相同的文本切片。
/// </para>
/// </summary>
public readonly record struct InlineSpan(int StartOffset, int Length)
{
    /// <summary>取该节点在给定文本中的原样切片；区间越界时返回 <see langword="null"/>。</summary>
    public string? Slice(string text)
    {
        if (StartOffset < 0 || Length < 0 || StartOffset + Length > text.Length)
        {
            return null;
        }

        return text.Substring(StartOffset, Length);
    }
}
