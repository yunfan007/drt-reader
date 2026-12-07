using System;

namespace Perisc.Safety;

/// <summary>
/// SRT 的四步执行器（PSS 标准 3.8 ②、5.4 ②）：申报 → 裁决 → 执行 → 审计。
/// <para>
/// 全类型族共用这一条路径，是为了让「四步不跳步」只有一处实现——
/// 若每个函数各写一遍，就会出现有的函数只申报不审计、有的函数裁决失败仍执行（3.8 ② 判据 ②③）。
/// </para>
/// <para>
/// <b>为什么不对 <c>Limit</c> 做退让重报（设计取舍，别再改回去）。</b>
/// 模块按 2.1 对申报有频控（默认 10 次/秒），超限时给出 <c>PssCode.Limit</c>；
/// 它的语义是"报得太密"，不是"这件事不许做"。所以看起来「睡一个窗口再申报一次」很自然——
/// 但那条路的代价是<b>把一个同步 API 变成会阻塞调用线程的 API</b>：
/// </para>
/// <list type="number">
/// <item>SRT 是同步 API，而本程序从<b>界面线程</b>调用它（打开文档、保存、复制粘贴都在 UI 线程上）；
/// 一次 1 秒的等待就是一次 1 秒的界面冻结——9.6.4 / D-14 明令禁止的形态，
/// 只不过藏在库文件里，静态扫描看不到。</item>
/// <item>触发它的不只是频控：审计待写队列有积压时同样返回 <c>Limit</c>（3.6.1 的闸门）。
/// 磁盘繁忙或写满时队列会一直有积压，于是每一次操作都冻一次——不是偶发，是持续。</item>
/// <item>本库自己的立场也一样：<c>SafetyClient.ConsultAsync</c> 特意把
/// <c>Task.Wait(timeout)</c> 换成 <c>CancelAfter</c>，理由就是「不占住一个线程干等」。</item>
/// </list>
/// <para>
/// 所以这里的处置是 <b>fail-closed 但不等待</b>：<c>Limit</c> 与其他拒绝一样走
/// 「不执行 + 返回可识别结果」（3.8 ③），由调用方当场给用户一句可读的话。
/// 而「申报频率」本身是<b>可声明</b>的（2.1 默认 10 次/秒、硬上限 100 次/秒）——
/// 需要高节拍的场景（自检框架以机器速度扮演用户）应当在建立客户端时声明，
/// 而不是靠在这里睡觉去迁就（见 <c>SafetyOptions.AskRateLimitPerSecond</c>）。
/// </para>
/// <para>
/// 库侧另有 4.3 第 4 条的许可缓存：同一（行为 + 对象 + 匹配模式）在许可有效期内重复申报
/// <b>不消耗频控额度</b>（缓存判定在频控之前）。所以"反复做同一件事"本来就不会撞上限。
/// </para>
/// </summary>
internal static class SafeExecutor
{
    /// <summary>执行无返回值的敏感动作。</summary>
    internal static SafeResult Run(string action, string target, string reason,
                                   Action execute,
                                   MatchMode matchMode = MatchMode.Exact,
                                   TimeSpan? ttl = null)
        => RunCore(action, target, reason, matchMode, ttl, () =>
        {
            execute();
            return true;
        }).ToVoid();

    /// <summary>执行有返回值的敏感动作。</summary>
    internal static SafeResult<T> Run<T>(string action, string target, string reason,
                                         Func<T> execute,
                                         MatchMode matchMode = MatchMode.Exact,
                                         TimeSpan? ttl = null)
        => RunCore(action, target, reason, matchMode, ttl, execute);

    private static SafeResult<T> RunCore<T>(string action, string target, string reason,
                                            MatchMode matchMode, TimeSpan? ttl, Func<T> execute)
    {
        // 保护总开关关闭时，跳过申报→裁决→执行→审计四步，直接执行。
        if (!SafeRuntime.IsProtectionEnabled)
        {
            try
            {
                return new SafeResult<T>(PssCode.Ok, "安全保护已关闭，直接执行", execute(), true);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new SafeResult<T>(PssCode.Internal, "执行失败：" + ex.Message, default, false);
            }
        }

        // ── ① 申报 ──
        // 行为编号必须取自 4.6 的既有编号（3.8「等效不增强」）：自造编号等于新增敏感能力。
        if (string.IsNullOrWhiteSpace(action) || !BehaviorCatalog.Exists(action))
        {
            return new SafeResult<T>(PssCode.BadArg, "行为编号不在 4.6 的全集内：" + action, default, false);
        }
        if (string.IsNullOrWhiteSpace(target))
        {
            return new SafeResult<T>(PssCode.BadArg, "申报对象为空（4.3 对象粒度）", default, false);
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            return new SafeResult<T>(PssCode.BadArg, "申报理由为空（5.9 BadArg）", default, false);
        }

        var client = SafeRuntime.Client;
        if (client.State == ModuleState.Unavailable)
        {
            // 模块不可用即 fail-closed（3.6）：不得自行放行。
            return new SafeResult<T>(PssCode.NoModule, "模块不可用，已拒绝该操作（fail-closed）", default, false);
        }

        Decision decision;
        try
        {
            decision = client.Ask(new AskRequest(action, target, reason, matchMode, ttl));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // 5.11 第 1 条：除进程级灾难外不得以异常表达业务失败。
            return new SafeResult<T>(PssCode.Internal, "申报过程异常：" + ex.Message, default, false);
        }

        // ── ② 裁决 ──
        // deny / ask 未决 / 超时 / 限额，一律不执行（3.8 ③ 同失败语义；不得部分执行、不得静默成功）。
        if (decision is null)
        {
            return new SafeResult<T>(PssCode.NoModule, "申报未返回结果，按拒绝处理", default, false);
        }
        if (!decision.IsAllowed)
        {
            return new SafeResult<T>(decision.Code, decision.Detail, default, false, decision.RequestId);
        }

        // ── ③ 执行 ──
        T value;
        var started = Environment.TickCount64;
        try
        {
            value = execute();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // 执行期异常不是裁决结果，但同样要留痕：已获许可却未成功，属可追溯事实。
            Audit(client, action, target, AuditDecision.Allow, PssCode.Internal,
                  AuditLayer.Arm, "已获许可但执行失败：" + ex.GetType().Name, decision.RequestId,
                  Environment.TickCount64 - started);
            return new SafeResult<T>(PssCode.Internal, "执行失败：" + ex.Message, default, false, decision.RequestId);
        }

        // ── ④ 审计 ──
        // 5.5：必须在本调用栈内当场尝试写入，不得丢给后台线程。
        Audit(client, action, target, AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
              decision.Detail, decision.RequestId, Environment.TickCount64 - started);
        return new SafeResult<T>(PssCode.Ok, decision.Detail, value, true, decision.RequestId);
    }

    /// <summary>把一次裁决与结果写入审计（5.5：在本调用栈内当场尝试；写不下由模块按 3.6.1 处置）。</summary>
    private static void Audit(SafetyClient client, string action, string target,
                              AuditDecision decision, PssCode code, AuditLayer layer,
                              string detail, string? requestId, long elapsedMs)
    {
        try
        {
            client.Record(new AuditRecord(
                program: client.ProgramId ?? "unknown-program",
                action: action,
                target: target,
                decision: decision,
                code: code,
                layer: layer,
                detail: detail,
                requestId: requestId,
                duration: TimeSpan.FromMilliseconds(elapsedMs)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // 审计写不下的处置由 AuditFailurePolicy 在模块内完成（3.6.1）；
            // 此处吞掉是为了不让「补记失败」反过来改变已执行动作的返回值语义。
            _ = ex;
        }
    }

    private static SafeResult ToVoid(this SafeResult<bool> source)
        => new(source.Code, source.Detail, source.Executed, source.RequestId);
}
