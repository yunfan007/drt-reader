namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 类实例的登记簿（13.13、13.12.3）：给每个实例一个稳定的 64 位句柄，并支持按句柄取回。
/// <para>
/// 句柄按实例的**建立顺序**编号，因此同一份文档在同一份输入下得到同一串句柄（17.3）。
/// 句柄只用于伪内存里存放 <c>Object</c> 值时的载荷，不暴露给文档文本。
/// </para>
/// </summary>
internal sealed class PrtaObjectRegistry
{
    private readonly Dictionary<PrtaInstance, long> _handles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<long, PrtaValue> _values = [];
    private long _next = 1;

    /// <summary>本帧已建立的实例数（18.1 的活动实例数上限按它判）。</summary>
    public int Count { get; private set; }

    /// <summary>登记一个实例并返回其句柄；同一实例恒得同一句柄。</summary>
    public long Register(PrtaInstance instance)
    {
        if (_handles.TryGetValue(instance, out var existing))
        {
            return existing;
        }

        var handle = _next++;
        _handles[instance] = handle;
        _values[handle] = PrtaValue.FromInstance(instance);
        Count++;
        return handle;
    }

    /// <summary>取一个实例值的句柄（实例已登记过则复用）。</summary>
    public long HandleOf(PrtaValue value) =>
        value.Instance is { } instance
            ? Register(instance)
            : throw new PrtaRuntimeException("E_TYPE", "需要 Object，实际为「" + value.TypeName() + "」");

    /// <summary>按句柄取回实例值；句柄不认识时 <c>E_MEM</c>（编码已不可信）。</summary>
    public PrtaValue ByHandle(long handle) =>
        _values.TryGetValue(handle, out var value)
            ? value
            : throw new PrtaRuntimeException("E_MEM", "句柄引用的实例不在本帧："
                                                     + handle.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
