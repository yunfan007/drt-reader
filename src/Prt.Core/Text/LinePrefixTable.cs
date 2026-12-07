namespace Prt.Core.Text;

/// <summary>
/// **逐行容器前缀表**（映射层，P0.2）：每一行在被块级解析之前，被容器前缀剥掉的那一段文本。
/// <para>
/// 典型值是引用块的 <c>&gt; </c>；嵌套引用会累积成 <c>&gt; &gt; </c>。写入侧据此把跨行内容
/// **逐行补回前缀**，而不是拿"块自身的列号"去反推——反推在引用里恰好等价，但它是一条
/// 隐式假设（"块内每行的前缀都一样且等于首行的"），一旦容器形态变化就会错位。
/// </para>
/// <para>
/// 口径：只记录解析器**真正剥掉**的前缀。列表标记（<c>- </c>）与续行缩进都**不**记在这里——
/// 前者不是前缀（条目块自身就从标记处开始，正文由列号定位），后者在标准 6.6 下不参与语义、
/// 且被当作正文的一部分解析。它们各有各的处理（见 P1 实施记录与列表一期）。
/// </para>
/// </summary>
public sealed class LinePrefixTable
{
    private readonly Dictionary<int, string> _byLine = new();

    /// <summary>该行在块内容之前被剥掉的前缀文本（没有则为空串）。</summary>
    public string PrefixOf(int line) => _byLine.TryGetValue(line, out var prefix) ? prefix : string.Empty;

    /// <summary>该行前缀的字符数。</summary>
    public int PrefixLengthOf(int line) => PrefixOf(line).Length;

    /// <summary>是否记录了该行的前缀（用于区分"空前缀"与"没记录"）。</summary>
    public bool HasPrefix(int line) => _byLine.ContainsKey(line);

    /// <summary>已记录的行数（诊断用）。</summary>
    public int Count => _byLine.Count;

    /// <summary>
    /// 累加一层容器前缀（由外向内依次调用，因此嵌套容器的前缀天然按顺序拼起来）。
    /// </summary>
    internal void Append(int line, string prefix)
    {
        if (prefix.Length == 0)
        {
            return;
        }

        _byLine[line] = PrefixOf(line) + prefix;
    }
}
