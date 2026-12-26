namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// DJA 编译期注入的元信息快照（标准 14.9）：文档元信息、页面信息、环境绑定与外置变量。
/// 运行期只读，不引入时间、随机数或其他可变状态。
/// </summary>
public sealed class PrtaMetaValues
{
    /// <summary>空快照：所有源路径都解析为 <c>null</c>。</summary>
    public static PrtaMetaValues Empty { get; } = new();

    /// <summary><c>meta:键</c> 对应的值；键不存在时解析为 <c>null</c>。</summary>
    public IReadOnlyDictionary<string, PrtaValue> Meta { get; init; } =
        new Dictionary<string, PrtaValue>(StringComparer.Ordinal);

    /// <summary><c>page.title</c>；未声明时为 <c>null</c>。</summary>
    public PrtaValue? PageTitle { get; init; }

    /// <summary><c>page.date</c>；文档日期未声明或不合法时为 <c>null</c>。</summary>
    public PrtaValue? PageDate { get; init; }

    /// <summary><c>env:名</c> 对应的渲染器环境绑定。</summary>
    public IReadOnlyDictionary<string, PrtaValue> Environment { get; init; } =
        new Dictionary<string, PrtaValue>(StringComparer.Ordinal);

    /// <summary><c>f:名</c> 对应的外置变量。</summary>
    public IReadOnlyDictionary<string, PrtaValue> Externals { get; init; } =
        new Dictionary<string, PrtaValue>(StringComparer.Ordinal);

    /// <summary>
    /// 按标准 14.9 的四种源路径取值；键不存在或未注入一律返回 <see cref="PrtaValue.Null"/>。
    /// </summary>
    public PrtaValue Resolve(string path)
    {
        if (path.StartsWith("meta:", StringComparison.Ordinal))
        {
            return Meta.TryGetValue(path["meta:".Length..], out var value) ? value : PrtaValue.Null;
        }

        if (string.Equals(path, "page.title", StringComparison.Ordinal))
        {
            return PageTitle ?? PrtaValue.Null;
        }

        if (string.Equals(path, "page.date", StringComparison.Ordinal))
        {
            return PageDate ?? PrtaValue.Null;
        }

        if (path.StartsWith("env:", StringComparison.Ordinal))
        {
            return Environment.TryGetValue(path["env:".Length..], out var value) ? value : PrtaValue.Null;
        }

        if (path.StartsWith("f:", StringComparison.Ordinal))
        {
            return Externals.TryGetValue(path["f:".Length..], out var value) ? value : PrtaValue.Null;
        }

        return PrtaValue.Null;
    }
}