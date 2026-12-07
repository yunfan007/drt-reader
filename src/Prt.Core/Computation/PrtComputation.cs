using Prt.Core.Parsing;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Runtime;

namespace Prt.Core.Computation;

/// <summary>
/// 交互组件的事件入口（15.9）：文档层对外的唯一触发方式。
/// <para>
/// **为什么放在 Core**：事件调用要同时动两样东西——引擎里的会话状态，与语法树里
/// <c>[[output:ID]]</c> 节点的值。谁都不该绕过 Core 自己去改其中一半，否则界面与导出会不一致。
/// </para>
/// </summary>
public static class PrtComputation
{
    /// <summary>文档声明的交互组件（15.8）；未启用计算或没有组件时为空。</summary>
    public static IReadOnlyList<PrtaComponent> Components(PrtDocument document) =>
        document.Session?.Components ?? [];

    /// <summary>
    /// 某个 <c>::: run type="prtui"</c> 块对应的组件声明：按块头 <c>id=</c> 对号。
    /// 渲染器拿到的只有块，组件表在会话里，这一步是两者唯一的桥。
    /// </summary>
    public static PrtaComponent? ComponentFor(PrtDocument document, ComputationBlock block)
    {
        if (document.Session is not { } session)
        {
            return null;
        }

        var header = ParsingHelpers.ParseHeader(block.Header);
        return header.Parameters.TryGetValue("id", out var id)
            ? session.Components.FirstOrDefault(c => string.Equals(c.Id, id.Trim(), StringComparison.Ordinal))
            : null;
    }

    /// <summary>读组件 <c>bind</c> 目标的当前值（15.8.1 的回显值）。</summary>
    public static bool TryReadBinding(PrtDocument document, PrtaComponent component, out PrtaValue value)
    {
        value = PrtaValue.Null;
        return document.Session?.TryReadBinding(component, out value) ?? false;
    }

    /// <summary>
    /// 触发一次事件调用（15.9）：成功则端口节点随之刷新；失败时不改动任何可见状态。
    /// </summary>
    public static bool TryRaise(
        PrtDocument document,
        string eventName,
        string componentId,
        PrtaValue value,
        out PrtaEventResult result)
    {
        result = PrtaEventResult.Failure(new PrtaRunError("E_UI", "本文件没有可执行的交互组件。", componentId, 0));
        if (document.Session is not { } session)
        {
            return false;
        }

        result = session.Raise(eventName, componentId, value);
        if (!result.Ok)
        {
            return false;
        }

        RefreshPorts(document, session);
        return true;
    }

    /// <summary>把会话里的值写回语法树：端口节点取端口序列，<c>[[output:$变量]]</c> 取变量当前值。</summary>
    public static void RefreshPorts(PrtDocument document, PrtaSession session) =>
        ComputationPass.RefreshOutputs(document.Root, session);
}
