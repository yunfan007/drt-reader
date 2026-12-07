namespace Prt.Core.Syntax;

/// <summary>一个块的**块头区间**记录：按出现顺序的参数区间表 ＋ 自由文本区间。</summary>
public sealed class BlockHeaderSpan
{
    /// <summary>
    /// 块头所在源码行（1 基，与 <see cref="PrtNode.Line"/> 同口径）。
    /// <para>
    /// 由块解析器在挂到块上时回填：<c>ParseFenceLine</c> 只看得到行文本，不知道绝对行号。
    /// 读取侧用它核对元数据是否对应当前这一行（不符即回退现场扫描）。
    /// </para>
    /// </summary>
    public int Line { get; set; }

    /// <summary>头部文本（类型名之后那段，已去两端空白）在行内的起始下标。</summary>
    public int HeaderStart { get; init; }

    /// <summary>头部文本本身，供 <see cref="Matches"/> 核对区间口径。</summary>
    public string HeaderText { get; init; } = string.Empty;

    /// <summary>按出现顺序记录的参数（含裸标志与"引号未闭合"的参数）。</summary>
    public IReadOnlyList<BlockHeaderParameter> Parameters { get; init; } = Array.Empty<BlockHeaderParameter>();

    /// <summary>块头尾部的自由文本；没有自由文本时为 <c>null</c>。</summary>
    public BlockHeaderParameter? FreeText { get; init; }

    /// <summary>
    /// 本元数据的**行内下标**是否与给定行文本对得上。
    /// <para>
    /// 为什么需要它：带容器前缀的块（`&gt; ::: figure caption="x"`）由**去掉前缀后的**子文本
    /// 解析，元数据的下标因此与调用方手上的原始行错开若干字符——直接用就会改错位置。
    /// 前缀长度按行记录属 P0.2（逐行容器前缀）；在那之前，对不上的行一律回退现场扫描。
    /// </para>
    /// </summary>
    public bool Matches(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return HeaderStart >= 0
               && HeaderStart + HeaderText.Length <= line.Length
               && line.AsSpan(HeaderStart, HeaderText.Length).SequenceEqual(HeaderText.AsSpan());
    }

    /// <summary>按名取参数（大小写不敏感，与解析器一致）。</summary>
    /// <remarks>
    /// 同名出现多次时：**取值参数优先于裸标志**（解析器的 <c>GetParam</c> 只认 `=` 参数，
    /// `toc toc="false"` 这种写法里生效的是后者），同为取值参数时取最先出现的那个。
    /// </remarks>
    public BlockHeaderParameter? Find(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        BlockHeaderParameter? flag = null;
        foreach (var candidate in Parameters)
        {
            if (!string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!candidate.IsFlag)
            {
                return candidate;
            }

            flag ??= candidate;
        }

        return flag;
    }
}
