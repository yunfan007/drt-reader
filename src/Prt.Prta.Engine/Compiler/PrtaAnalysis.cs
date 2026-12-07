namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 一次文档级静态校验的完整产物：可执行块的分析结果 + 自定义类表（含各自方法体的分析结果）。
/// <para>
/// 两者必须一起交给解释器：<c>NEW</c> 要找类、<c>CALL @类.方法</c> 要找方法，
/// 只给块表的解释器会把每个类调用都判成「目标不存在」。
/// </para>
/// </summary>
internal sealed class PrtaAnalysis
{
    /// <summary>按文档顺序排列的块分析结果（含端口占位块）。</summary>
    public required List<BlockAnalysis> Blocks { get; init; }

    /// <summary>按声明顺序排列的自定义类。</summary>
    public required List<PrtaClass> Classes { get; init; }

    /// <summary>运行块与全部方法体的分析结果（控制流配对、跨类调用校验都扫这一份）。</summary>
    public IEnumerable<BlockAnalysis> AllBodies => Blocks.Concat(
        Classes.SelectMany(c => c.Methods).Select(m => m.Analysis).OfType<BlockAnalysis>());
}
