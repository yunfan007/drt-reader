namespace Prt.App.Services;

/// <summary>
/// 纯文本查找 / 替换（P5，§4.8 第 3 行）。
/// <para>
/// 口径与源码栏既有查找**完全一致**：普通子串匹配、不引入正则；区分大小写由调用方给出。
/// 之所以抽成不碰控件的纯函数：命中枚举与替换是要被逐条验证的（大小写、重叠、
/// 空针、替换串包含针等边界），把这些逻辑埋在事件处理里就没法单独测。
/// </para>
/// </summary>
internal static class PrtSearch
{
    /// <summary>一处命中：源码下标与长度。</summary>
    /// <param name="Index">命中起点（相对传入的文本）。</param>
    /// <param name="Length">命中长度（等于针长）。</param>
    public readonly record struct SearchHit(int Index, int Length)
    {
        /// <summary>结束下标（不含）。</summary>
        public int End => Index + Length;
    }

    /// <summary>
    /// 枚举全部命中（**不重叠**：命中之后从该处末尾继续找）。
    /// 空针返回空列表（"查找空串"没有意义，也不该把每个字符都算成命中）。
    /// </summary>
    public static List<SearchHit> FindAll(string text, string needle, bool matchCase)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(needle);

        var hits = new List<SearchHit>();
        if (needle.Length == 0 || text.Length == 0)
        {
            return hits;
        }

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var position = 0;
        while (position <= text.Length - needle.Length)
        {
            var index = text.IndexOf(needle, position, comparison);
            if (index < 0)
            {
                break;
            }

            hits.Add(new SearchHit(index, needle.Length));
            position = index + needle.Length;
        }

        return hits;
    }

    /// <summary>
    /// 全部替换；返回替换后的文本与替换处数。
    /// <para>替换串里即使包含针也不会被再次替换（一遍扫过，不做递归替换）。</para>
    /// </summary>
    public static string ReplaceAll(
        string text,
        string needle,
        string replacement,
        bool matchCase,
        out int count)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(needle);
        ArgumentNullException.ThrowIfNull(replacement);

        count = 0;
        if (needle.Length == 0)
        {
            return text;
        }

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var builder = new System.Text.StringBuilder(text.Length);
        var position = 0;

        while (position <= text.Length - needle.Length)
        {
            var index = text.IndexOf(needle, position, comparison);
            if (index < 0)
            {
                break;
            }

            builder.Append(text, position, index - position).Append(replacement);
            position = index + needle.Length;
            count++;
        }

        if (count == 0)
        {
            return text;
        }

        builder.Append(text, position, text.Length - position);
        return builder.ToString();
    }

    /// <summary>给定文本里的哪一处命中"当前"（用于下一个 / 上一个）：<paramref name="from"/> 之后的第一处，找不到则回绕。</summary>
    public static int NextHitIndex(IReadOnlyList<SearchHit> hits, int from, bool forward)
    {
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count == 0)
        {
            return -1;
        }

        if (forward)
        {
            for (var i = 0; i < hits.Count; i++)
            {
                if (hits[i].Index >= from)
                {
                    return i;
                }
            }

            return 0;   // 回绕
        }

        for (var i = hits.Count - 1; i >= 0; i--)
        {
            if (hits[i].End <= from)
            {
                return i;
            }
        }

        return hits.Count - 1;   // 回绕
    }
}
