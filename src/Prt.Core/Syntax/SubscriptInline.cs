namespace Prt.Core.Syntax;

/// <summary>下标 `~…~`（标准 7.2）。</summary>
public sealed class SubscriptInline : PrtInline
{
    public List<PrtInline> Children { get; } = new();
}
