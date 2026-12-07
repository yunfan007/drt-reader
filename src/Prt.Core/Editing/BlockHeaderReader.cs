using Prt.Core.Parsing;

namespace Prt.Core.Editing;

/// <summary>
/// 块头行**读取**（与 <see cref="BlockHeaderWriter"/> 配对）：算清"块头里有没有这个参数、它的值在哪一段"。
/// <para>
/// 为什么要有它：改块头参数的地方不止一处（属性面板、章节标题、插图题注、行内参数改写），
/// 每一处若各自去 <c>string.IndexOf</c> 反扫，迟早出现"某处定位到别的参数值里"这种错位。
/// 这里把"扫"收成一处**纯函数**：不碰控件、可以被自检直接覆盖。
/// </para>
/// <para>
/// <b>区间只有一处真相</b>（P0.1）：标准形态的块头行（`:::` 起头的起始行）走的就是解析器识别围栏时用的
/// 那一份扫描（<see cref="ParsingHelpers.TryScanHeaderSpan"/>），本类只是它的薄适配层——按名取值区间，
/// 而不是另写一套"看起来一样"的字符串搜索。调用方手上有块时，应优先读
/// <see cref="Prt.Core.Syntax.PrtBlock.BlockHeader"/>；本类就是"元数据不可用"时的回退路径。
/// </para>
/// <para>区间口径：返回值均为**行内下标**（相对于传入的块头行文本），不是整篇文档下标。</para>
/// </summary>
public static class BlockHeaderReader
{
    /// <summary>
    /// 取参数 <paramref name="parameterName"/> 的值区间：<c>name=值</c> 的"值"部分。
    /// <para>
    /// 值可以是双引号括起来的（此时不含引号本身，<paramref name="quoted"/> 为 true），
    /// 也可以是不带引号的裸值（取到下一个空白为止）。下列情况返回 false：
    /// 参数不存在、参数是裸标志（`toc` 没有值）、引号未闭合（**不猜**位置）。
    /// </para>
    /// </summary>
    public static bool TryGetParameterValueRange(
        string headerLine,
        string parameterName,
        out int valueStart,
        out int valueLength,
        out bool quoted)
    {
        ArgumentNullException.ThrowIfNull(headerLine);
        ArgumentException.ThrowIfNullOrEmpty(parameterName);

        valueStart = 0;
        valueLength = 0;
        quoted = false;

        // 标准形态（`:::` 起始行）：与解析器同一份扫描，结果必然同源。
        if (ParsingHelpers.TryScanHeaderSpan(headerLine, out var span) && span is not null)
        {
            if (span.Find(parameterName) is not { HasValue: true } parameter)
            {
                return false;
            }

            valueStart = parameter.ValueStart;
            valueLength = parameter.ValueLength;
            quoted = parameter.Quoted;

            // 裸值必须有内容才算"定位到了"；引号值即使为空（`k=""`）位置也是确定的。
            return valueLength > 0 || quoted;
        }

        return TryLegacyScan(headerLine, parameterName, out valueStart, out valueLength, out quoted);
    }

    /// <summary>
    /// 取块头**自由文本**（`::: section 我的标题` 里类型名之后那段）的区间。
    /// <para>
    /// 与解析器同源：只有解析器把余下部分当作自由文本时这里才有区间——
    /// 因此 `title="甲"` 这类参数区、以及"没有自由文本"的块头都返回 false。
    /// </para>
    /// </summary>
    public static bool TryGetFreeTextRange(string headerLine, out int start, out int length)
    {
        ArgumentNullException.ThrowIfNull(headerLine);

        start = 0;
        length = 0;

        if (!ParsingHelpers.TryScanHeaderSpan(headerLine, out var span)
            || span?.FreeText is not { } freeText
            || freeText.ValueLength == 0)
        {
            return false;
        }

        start = freeText.ValueStart;
        length = freeText.ValueLength;
        return true;
    }

    /// <summary>
    /// **旧口径**的现场扫描：在整行里找 `name=`（前面必须是空白或行首），值取引号内或到下一个空格。
    /// <para>
    /// 只在一种情况下还会走到这里：行不是标准形态的块头行——典型是**带容器前缀**的块头
    /// （`&gt; ::: figure caption="x"` / `- ::: note title="甲"`）。这类行由解析器**去掉前缀后**的子文本
    /// 解析，元数据的行内下标与调用方手上的原始行错开若干字符，只能按"就在这一行里找"的旧口径定位；
    /// 逐行容器前缀区间由 P0.2 提供之后，这条路径即可删除（见 P0.1 收尾方案 §4.3）。
    /// </para>
    /// </summary>
    private static bool TryLegacyScan(
        string headerLine,
        string parameterName,
        out int valueStart,
        out int valueLength,
        out bool quoted)
    {
        valueStart = 0;
        valueLength = 0;
        quoted = false;

        var token = parameterName + "=";
        var found = headerLine.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        while (found >= 0)
        {
            // 前面必须是空白（或行首）：否则 `xname=` 会命中 `name=`。
            if (found == 0 || char.IsWhiteSpace(headerLine[found - 1]))
            {
                break;
            }

            found = headerLine.IndexOf(token, found + 1, StringComparison.OrdinalIgnoreCase);
        }

        if (found < 0)
        {
            return false;
        }

        var value = found + token.Length;
        while (value < headerLine.Length && headerLine[value] == ' ')
        {
            value++;
        }

        if (value < headerLine.Length && headerLine[value] == '"')
        {
            var close = headerLine.IndexOf('"', value + 1);
            if (close < 0)
            {
                return false;   // 引号未闭合：定位不了值，交给调用方给出可读原因
            }

            valueStart = value + 1;
            valueLength = close - value - 1;
            quoted = true;
            return true;
        }

        var end = value;
        while (end < headerLine.Length && headerLine[end] != ' ')
        {
            end++;
        }

        valueStart = value;
        valueLength = end - value;
        return valueLength > 0;
    }
}
