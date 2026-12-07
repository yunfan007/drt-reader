using System.Globalization;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一帧私有的一块伪内存（13.12）：字节寻址、地址由帧深与分配序号确定性生成。
/// <para>
/// **为什么字节是「假」的**：地址与宿主机地址无关，只由 <c>(d, n, al)</c> 经 SplitMix64 求出
/// （13.12.2）。这样同一份文档在任何平台、任何时刻都得到同一串地址，第三方可独立复算（17.3、20.1）。
/// </para>
/// <para>
/// **占用表按区间判据**（13.12.5）：候选地址被接受的条件是「它与本帧全部在册区间都不相交」，
/// 而不是「块首地址不同」。32 位地址下相邻候选的最小间隔只有 2，对齐会抹掉低位，
/// 只比较块首会让两个块共用一段地址而静默损坏数据——这正是标准点名要避免的实现。
/// </para>
/// </summary>
internal sealed class PrtaMemory
{
    private const ulong AddressRing = 0x1_0000_0000UL;

    private readonly int _depth;
    private readonly PrtaRunOptions _options;
    private readonly List<Block> _blocks = [];
    private readonly List<Pool> _pools = [];
    private readonly List<Interval> _occupied = [];
    private readonly Dictionary<PrtaValue, long> _handles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<long, PrtaValue> _handleValues = [];

    private long _attempt;
    private long _totalBytes;
    private long _nextHandle = 1;

    public PrtaMemory(int depth, PrtaRunOptions options)
    {
        _depth = depth;
        _options = options;
    }

    /// <summary>已开出的字节总数（池容量在建立时全额计入，13.12.6）。</summary>
    public long TotalBytes => _totalBytes;

    /// <summary>活动块数（区块与池各自计入）。</summary>
    public int BlockCount => _blocks.Count(b => b.Alive) + _pools.Sum(p => p.Chunks.Count(c => c.Alive)) + _pools.Count;

    /// <summary>
    /// 确定性候选地址（13.12.2 的纯函数）：<c>s = d·2³² + n</c> 经 SplitMix64 混洗后取高 32 位，
    /// 再按 <paramref name="align"/> 向上取整。只用 64 位整数，不读时间、随机数或宿主状态。
    /// </summary>
    public static uint Candidate(int depth, long attempt, int align)
    {
        var s = ((ulong)(uint)depth << 32) + (uint)attempt;
        var z = s + 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        var h = z ^ (z >> 31);
        var candidate = (uint)(h >> 32);
        if (align > 1)
        {
            var mask = (uint)align - 1;
            candidate = (candidate + mask) & ~mask;
        }

        return candidate;
    }

    /// <summary>开出一块长度为 <paramref name="length"/> 字节的块，返回首字节地址。</summary>
    public uint Allocate(int length, int align)
    {
        if (length < 0)
        {
            throw new PrtaRuntimeException("E_NUM", "伪内存块长度不得为负：" + length.ToString(CultureInfo.InvariantCulture));
        }

        if (length > Math.Min(_options.MaxBlockBytes, _options.MaxMemoryBytes))
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "单次伪内存申请长度超过上限：" + length.ToString(CultureInfo.InvariantCulture) + " 字节");
        }

        if (_totalBytes + length > _options.MaxMemoryBytes)
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "伪内存容量不足（上限 " + _options.MaxMemoryBytes.ToString(CultureInfo.InvariantCulture) + " 字节）");
        }

        var address = Reserve(length, align);
        _blocks.Add(new Block(address, length));
        _totalBytes += length;
        EnforceBlockLimit();
        return address;
    }

    /// <summary>把一个容量的池作为一个区间开进帧地址空间，返回池的帧地址（13.12.6）。</summary>
    public uint AllocatePool(int capacity)
    {
        if (capacity <= 0)
        {
            throw new PrtaRuntimeException("E_NUM", "内存池容量必须为正：" + capacity.ToString(CultureInfo.InvariantCulture));
        }

        if (capacity > _options.MaxPoolCapacity)
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "内存池容量超过上限：" + capacity.ToString(CultureInfo.InvariantCulture) + " 字节");
        }

        if (_pools.Count >= _options.MaxPools)
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "内存池数超过上限：" + _options.MaxPools.ToString(CultureInfo.InvariantCulture));
        }

        if (_totalBytes + capacity > _options.MaxMemoryBytes)
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "伪内存容量不足（上限 " + _options.MaxMemoryBytes.ToString(CultureInfo.InvariantCulture) + " 字节）");
        }

        var address = Reserve(capacity);
        var pool = new Pool(address, capacity);
        _pools.Add(pool);
        _totalBytes += capacity;
        EnforceBlockLimit();
        return address;
    }

    private void EnforceBlockLimit()
    {
        if (BlockCount > _options.MaxMemoryBlocks)
        {
            throw new PrtaRuntimeException("E_RESOURCE",
                "活动伪内存块数超过上限：" + _options.MaxMemoryBlocks.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>按分配算法求一个未被占用的首字节地址，并把它的区间登记进占用表。</summary>
    private uint Reserve(int length, int align = 1)
    {
        for (var guard = 0; guard < 1 << 20; guard++)
        {
            var candidate = Candidate(_depth, _attempt, align);
            _attempt++;
            if (candidate == 0 || IntersectsOccupied(candidate, length))
            {
                continue;
            }

            _occupied.AddRange(Segments(candidate, length));
            return candidate;
        }

        throw new PrtaRuntimeException("E_RESOURCE", "伪内存地址分配未能收敛");
    }

    /// <summary>候选区间与本帧在册区间是否相交（按地址环切段后比较）。</summary>
    private bool IntersectsOccupied(uint start, int length)
    {
        foreach (var piece in Segments(start, length))
        {
            foreach (var used in _occupied)
            {
                if (piece.Start < used.End && used.Start < piece.End)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>把「首字节 + 长度」按 2³² 地址环切成至多两段，便于与占用表比较。</summary>
    private static IEnumerable<Interval> Segments(uint start, int length)
    {
        if (length <= 0)
        {
            yield break;
        }

        var end = (ulong)start + (ulong)length;
        if (end <= AddressRing)
        {
            yield return new Interval(start, end);
            yield break;
        }

        yield return new Interval(start, AddressRing);
        yield return new Interval(0, end - AddressRing);
    }

    /// <summary>按地址找块与块内偏移；<c>null</c>、块外、已释放一律 <c>E_MEM</c>。</summary>
    public (Block Block, int Offset) Resolve(uint address)
    {
        foreach (var block in _blocks)
        {
            if (block.Alive && block.Contains(address, out var offset))
            {
                return (block, offset);
            }
        }

        throw new PrtaRuntimeException("E_MEM", "地址不在本帧任何在册块内：" + address.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>解析一个必须是块首地址的操作数（<c>MEM_FREE</c> / <c>MEM_LEN</c>）。</summary>
    public Block ResolveBase(uint address)
    {
        foreach (var block in _blocks)
        {
            if (block.Alive && block.Start == address)
            {
                return block;
            }
        }

        throw new PrtaRuntimeException("E_MEM", "地址不是本帧在册块的首字节：" + address.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>释放整块；重复释放、释放块内偏移一律 <c>E_MEM</c>（13.12.4）。</summary>
    public void Free(uint address)
    {
        var block = ResolveBase(address);
        block.Alive = false;
    }

    /// <summary>
    /// <c>MEM_COPY</c>：按「先取源后写目的」搬字节（等价于 C 的 <c>memmove</c>，13.12.5 的约束条）。
    /// </summary>
    public void Copy(uint source, uint destination, int length)
    {
        var (from, fromOffset) = Resolve(source);
        var (to, toOffset) = Resolve(destination);
        if (length < 0)
        {
            throw new PrtaRuntimeException("E_NUM", "复制长度不得为负：" + length.ToString(CultureInfo.InvariantCulture));
        }

        if (fromOffset + length > from.Length || toOffset + length > to.Length)
        {
            throw new PrtaRuntimeException("E_MEM", "复制区间越出块边界");
        }

        var buffer = new byte[length];
        Array.Copy(from.Data, fromOffset, buffer, 0, length);
        Array.Copy(buffer, 0, to.Data, toOffset, length);
    }

    // ─────────────────────────────── 内存池 ───────────────────────────────

    /// <summary>找一个池的帧地址（必须是活池）。</summary>
    public Pool ResolvePool(uint address)
    {
        foreach (var pool in _pools)
        {
            if (pool.Address == address)
            {
                return pool;
            }
        }

        throw new PrtaRuntimeException("E_MEM", "地址不是本帧在册内存池：" + address.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 池内分配（13.12.6）：先看释放表的「最近归还者优先」，再看在册区块首地址升序，
    /// 最后自池内 0 起逐字节兜底。三条规则都只依赖池内历史，故同一输入下地址逐位可复现。
    /// </summary>
    public int PoolAllocate(Pool pool, int length)
    {
        if (length < 0)
        {
            throw new PrtaRuntimeException("E_NUM", "池内区块长度不得为负：" + length.ToString(CultureInfo.InvariantCulture));
        }

        if (pool.FreeBytes() < length)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "池内空闲字节不足");
        }

        var start = FindPoolSlot(pool, length);
        if (start < 0)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "池内空闲字节不足");
        }

        // 新区块覆盖到的归还表条目一并作废：这些字节又被占用了，不能再作为「可复用起点」。
        pool.Freed.RemoveAll(c => c.Start < start + length && start < c.Start + c.Length);
        pool.Chunks.Add(new Chunk(start, length));
        pool.Freed.RemoveAll(c => c.Start == start && c.Length == length);
        EnforceBlockLimit();
        return start;
    }

    private static int FindPoolSlot(Pool pool, int length)
    {
        for (var i = pool.Freed.Count - 1; i >= 0; i--)
        {
            if (Fits(pool, pool.Freed[i].Start, length))
            {
                return pool.Freed[i].Start;
            }
        }

        foreach (var chunk in pool.Chunks.Where(c => c.Alive).OrderBy(c => c.Start))
        {
            if (Fits(pool, chunk.Start, length))
            {
                return chunk.Start;
            }
        }

        for (var start = 0; start + length <= pool.Capacity; start++)
        {
            if (Fits(pool, start, length))
            {
                return start;
            }
        }

        return -1;
    }

    /// <summary>池内区间 [start, start+length) 完全落在池内且与在册区块不相交。</summary>
    private static bool Fits(Pool pool, int start, int length)
    {
        if (start < 0 || length < 0 || start + length > pool.Capacity)
        {
            return false;
        }

        foreach (var chunk in pool.Chunks)
        {
            if (chunk.Alive && start < chunk.Start + chunk.Length && chunk.Start < start + length)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>把池内区块归还给池，使其可被再次分配。</summary>
    public static void PoolFree(Pool pool, int start)
    {
        for (var i = 0; i < pool.Chunks.Count; i++)
        {
            var chunk = pool.Chunks[i];
            if (chunk.Start == start && chunk.Alive)
            {
                chunk.Alive = false;
                pool.Chunks.RemoveAt(i);
                pool.Freed.Add(chunk);
                return;
            }
        }

        throw new PrtaRuntimeException("E_MEM", "池地址不是该池的在册区块：" + start.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary><c>POOL_RESET</c>：整池归还，池本身保留（13.12.6）。</summary>
    public static void PoolReset(Pool pool)
    {
        foreach (var chunk in pool.Chunks)
        {
            pool.Freed.Add(chunk);
        }

        pool.Chunks.Clear();
    }

    // ───────────────────────────── 容器句柄（13.12.3） ─────────────────────────────

    /// <summary>取出（必要时分配）一个容器的 64 位句柄；同一容器恒得同一句柄。</summary>
    public long HandleOf(PrtaValue value)
    {
        if (_handles.TryGetValue(value, out var existing))
        {
            return existing;
        }

        var handle = _nextHandle++;
        _handles[value] = handle;
        _handleValues[handle] = value;
        return handle;
    }

    /// <summary>按句柄取回容器；句柄不认识时 <c>E_MEM</c>（编码已不可信）。</summary>
    public PrtaValue ValueOfHandle(long handle) =>
        _handleValues.TryGetValue(handle, out var value)
            ? value
            : throw new PrtaRuntimeException("E_MEM", "句柄引用的容器不在本帧："
                                                     + handle.ToString(CultureInfo.InvariantCulture));

    // ─────────────────────────────── 内部结构 ───────────────────────────────

    /// <summary>一段非环绕的地址区间 <c>[Start, End)</c>。</summary>
    private readonly record struct Interval(uint Start, ulong End);

    /// <summary>一块伪内存：首字节地址、长度、全部为零的字节区（13.12.3：未写入处读出 <c>E_MEM</c>）。</summary>
    internal sealed class Block
    {
        public Block(uint start, int length)
        {
            Start = start;
            Length = length;
            Data = new byte[length];
        }

        public uint Start { get; }

        public int Length { get; }

        public byte[] Data { get; }

        public bool Alive { get; set; } = true;

        /// <summary>地址是否落在本块内（按 2³² 地址环求块内偏移）。</summary>
        public bool Contains(uint address, out int offset)
        {
            var delta = address - Start;
            if (delta < (uint)Length)
            {
                offset = (int)delta;
                return true;
            }

            offset = -1;
            return false;
        }
    }

    /// <summary>一个池：帧地址、容量、在册区块与归还表（13.12.6）。</summary>
    internal sealed class Pool
    {
        public Pool(uint address, int capacity)
        {
            Address = address;
            Capacity = capacity;
        }

        public uint Address { get; }

        public int Capacity { get; }

        public List<Chunk> Chunks { get; } = [];

        public List<Chunk> Freed { get; } = [];

        public int FreeBytes() => Capacity - Chunks.Where(c => c.Alive).Sum(c => c.Length);
    }

    /// <summary>池内的一个区块：池地址（池内偏移）与长度。</summary>
    internal sealed class Chunk
    {
        public Chunk(int start, int length)
        {
            Start = start;
            Length = length;
        }

        public int Start { get; }

        public int Length { get; }

        public bool Alive { get; set; } = true;
    }
}
