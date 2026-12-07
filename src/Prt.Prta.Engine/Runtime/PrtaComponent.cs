namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一个交互组件（<c>type="prtui"</c>，15.8–15.10）：类型、标签、绑定目标与事件表。
/// <para>
/// 组件**不属于输出去向**（15.10）：它只按 <c>bind</c> 只读引用端口或计算变量的当前值；
/// 事件载荷交给处理器，写回一律由处理器的 <c>EMIT</c> 完成。
/// </para>
/// </summary>
public sealed class PrtaComponent
{
    /// <summary>组件 id（<c>id=</c> 属性，文档作用域内唯一）。</summary>
    public required string Id { get; init; }

    /// <summary>组件类型：<c>button</c> / <c>input</c> / <c>select</c> / <c>checkbox</c>。</summary>
    public required string Ui { get; init; }

    /// <summary>显示标签（<c>label=</c>）；缺省为 <c>null</c>。</summary>
    public string? Label { get; init; }

    /// <summary>绑定目标：<c>@端口</c> 或 <c>$变量</c>；缺省为 <c>null</c>（恒显示）。</summary>
    public string? Bind { get; init; }

    /// <summary><c>select</c> 的候选项（<c>options=</c> 的逗号分隔项）。</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>事件名 → 处理器块 id（15.9 的事件集合，不得扩展）。</summary>
    public IReadOnlyDictionary<string, string> Events { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}
