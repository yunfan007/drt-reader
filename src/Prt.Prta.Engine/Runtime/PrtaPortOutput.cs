namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一个 PRTOPT 端口的执行结果（15.5 / 15.11.2）。
/// <para>
/// 显示规则集中在这里，而不是散在三个渲染器与两个预览构建器里：
/// 「无 EMIT → 空白、单值 → 该值本身、多值 → 每值一行」是全格式一致的规定，
/// 让 HTML / Markdown / 纯文本 / 屏上预览各写一遍，迟早会有一处把单项也包成列表。
/// </para>
/// </summary>
public sealed class PrtaPortOutput
{
    /// <summary>端口 id（<c>[[output:ID]]</c> 的 ID）。</summary>
    public required string PortId { get; init; }

    /// <summary>按 <c>EMIT</c> 顺序累积的值。</summary>
    public required IReadOnlyList<PrtaValue> Values { get; init; }

    /// <summary>本端口所属运行是否失败；失败时 <see cref="Error"/> 非空。</summary>
    public PrtaRunError? Error { get; init; }

    /// <summary>是否已执行（未执行时显示占位文本，15.11.2）。</summary>
    public bool Executed { get; init; }

    /// <summary>是否为空列表（无 <c>EMIT</c>）。</summary>
    public bool IsEmpty => Values.Count == 0;

    /// <summary>
    /// 15.11.2 的就地显示文本：失败 → 错误信息；未执行 → 空串（由调用方决定占位文案）；
    /// 无值 → 空串；单值 → 该值；多值 → 每值一行。
    /// </summary>
    public string DisplayText
    {
        get
        {
            if (Error is { } error)
            {
                return error.DisplayText;
            }

            if (!Executed || Values.Count == 0)
            {
                return string.Empty;
            }

            if (Values.Count == 1)
            {
                return Values[0].ToDisplayText();
            }

            return string.Join("\n", Values.Select(v => v.ToDisplayText()));
        }
    }
}
