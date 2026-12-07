namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 指针所属的地址空间（13.12.6）：帧地址与池地址数值即使偶然相等也**语义不同**，
/// 跨用一律 <c>E_TYPE</c>。用类型而不是「看数值猜」来区分，是因为猜测会把合法程序判错，
/// 也会把非法程序放过。
/// </summary>
internal enum PrtaAddressSpace
{
    /// <summary>帧地址空间：<c>MEM_ALLOC</c> / <c>POOL_NEW</c> 给出的地址（13.12.1）。</summary>
    Frame,

    /// <summary>池地址空间：<c>POOL_ALLOC</c> 给出的池内偏移（0 至池容量 − 1）。</summary>
    Pool,
}
