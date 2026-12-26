namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 运行期资源限额（18.1 的规范默认值）。调用方只能在此范围内收紧或放松，
/// 上限即标准的硬上限——超出硬上限的请求不被接受，但**不**因此失败，
/// 而是按硬上限执行（18.1：超出默认值按硬上限执行并告警，超出硬上限产生 <c>E_RESOURCE</c>）。
/// </summary>
public sealed class PrtaRunOptions
{
    /// <summary>墙钟超时（毫秒），默认 1000，硬上限 5000。</summary>
    public int TimeoutMs { get; init; } = 1000;

    /// <summary>指令预算（步），默认 10 000，硬上限 1 000 000。</summary>
    public int MaxSteps { get; init; } = 10_000;

    /// <summary>递归深度，默认 256，硬上限 1024。</summary>
    public int MaxRecursionDepth { get; init; } = 256;

    /// <summary>单端口输出序列项数，默认 10 000。</summary>
    public int MaxPortItems { get; init; } = 10_000;

    /// <summary>单列表长度，默认 100 000。</summary>
    public int MaxListItems { get; init; } = 100_000;

    /// <summary>堆栈槽深度，默认 256。</summary>
    public int MaxStackDepth { get; init; } = 256;

    /// <summary>伪内存容量（字节），默认 4096，硬上限 65536（18.1）。</summary>
    public int MaxMemoryBytes { get; init; } = 4096;

    /// <summary>单次伪内存申请长度（字节），默认 1024，硬上限 65536。</summary>
    public int MaxBlockBytes { get; init; } = 1024;

    /// <summary>活动伪内存块数，默认 256，硬上限 4096。</summary>
    public int MaxMemoryBlocks { get; init; } = 256;

    /// <summary>内存池数，默认 16，硬上限 256。</summary>
    public int MaxPools { get; init; } = 16;

    /// <summary>单个内存池容量（字节），默认 4096，硬上限 65536。</summary>
    public int MaxPoolCapacity { get; init; } = 4096;

    /// <summary>活动类实例数，默认 1000，硬上限 100 000（18.1）。</summary>
    public int MaxInstances { get; init; } = 1000;

    /// <summary>编译期注入的元信息快照（标准 14.9，<c>LOADMETA</c> 的取值来源）。</summary>
    public PrtaMetaValues Metadata { get; init; } = PrtaMetaValues.Empty;

    /// <summary>按 18.1 的硬上限夹紧一份配置（防止文档通过块属性放大限额）。</summary>
    public PrtaRunOptions Clamp()
    {
        return new PrtaRunOptions
        {
            TimeoutMs = Math.Clamp(TimeoutMs, 1, 5000),
            MaxSteps = Math.Clamp(MaxSteps, 1, 1_000_000),
            MaxRecursionDepth = Math.Clamp(MaxRecursionDepth, 1, 1024),
            MaxPortItems = Math.Clamp(MaxPortItems, 1, 100_000),
            MaxListItems = Math.Clamp(MaxListItems, 1, 100_000),
            MaxStackDepth = Math.Clamp(MaxStackDepth, 1, 4096),
            MaxMemoryBytes = Math.Clamp(MaxMemoryBytes, 0, 65_536),
            MaxBlockBytes = Math.Clamp(MaxBlockBytes, 0, 65_536),
            MaxMemoryBlocks = Math.Clamp(MaxMemoryBlocks, 0, 4096),
            MaxPools = Math.Clamp(MaxPools, 0, 256),
            MaxPoolCapacity = Math.Clamp(MaxPoolCapacity, 0, 65_536),
            MaxInstances = Math.Clamp(MaxInstances, 0, 100_000),
            Metadata = Metadata ?? PrtaMetaValues.Empty,
        };
    }
}
