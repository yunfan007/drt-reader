using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Perisc.Safety;

/// <summary>
/// 模块一（ARM）：申报与审计入口（4.3，规范性）。
/// 全部公开成员以返回值表达结果，不抛异常（4.10 第 1 条；编程错误除外）。
/// </summary>
public sealed partial class SafetyClient : IDisposable
{
    private void OnPermitEnded(object? sender, PermitChangedEventArgs e)
    {
        // 6.1.4：线程池线程触发；回调异常被捕获并忽略（记一条 Internal 审计）。
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var handler = PermitChanged;
            if (handler is null)
            {
                return;
            }
            try
            {
                handler(this, e);
            }
            catch (Exception ex)
            {
                try
                {
                    _runtime.Audit?.AppendInternal(new AuditRecord(
                        _runtime.ProgramId, action: string.Empty, target: string.Empty,
                        AuditDecision.Allow, PssCode.Internal, AuditLayer.Arm,
                        detail: "PermitChanged 回调异常被忽略：" + ex.GetType().Name));
                }
                catch
                {
                    SafetyDiagnostics.ReportAuditChannelFailure("SafetyClient.CallbackRecord");
                    // 吞掉的是"回调异常的记录也写不进"（两级失败）；降级到"该异常只剩内存痕迹"。
                    // 事件本身已分发给订阅方，业务不受影响（PermitChanged 是通知语义，不是请求语义）。
                    // 何时应传播：不需要——在事件分发线程上抛出，会把一次记录失败升级为进程级故障。
                }
            }
        });
    }

    private static string AssignRequestId(AskRequest request)
    {
        if (string.IsNullOrEmpty(request.RequestId))
        {
            request.RequestId = "req-" + Guid.NewGuid().ToString("N");
        }
        return request.RequestId;
    }

    private static string? ValidateRequest(AskRequest request)
    {
        // 6.1.1 Ask 的 BadArg 判定全集（1~8），detail 指明是哪一条。
        if (!BehaviorCatalog.Exists(request.Action))
        {
            return $"行为编号不存在（3.6 共 63 项，大小写敏感）：{request.Action}";
        }
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return "Reason 为空白";
        }
        if (request.Reason.Length > 200)
        {
            return "Reason 超过 200 字符";
        }
        if (string.IsNullOrWhiteSpace(request.Target))
        {
            return "Target 为空白";
        }
        if (request.Target.Length > 1024)
        {
            return "Target 超过 1024 字符";
        }
        if (request.MatchMode != MatchMode.HostSuffix && (request.Target.Contains('*', StringComparison.Ordinal) || request.Target.Contains('?', StringComparison.Ordinal)))
        {
            return "Target 含通配符（*、?）";
        }

        var category = BehaviorCatalog.Find(request.Action)!.Category;
        var matchError = Matching.ValidateTarget(category, request.Target, request.MatchMode);
        if (matchError is not null)
        {
            return matchError;
        }

        if (request.Ttl is not null && (request.Ttl <= TimeSpan.Zero || request.Ttl > TimeSpan.FromHours(24)))
        {
            return "Ttl 必须大于零且不超过 24 小时";
        }
        if (request.MaxUses is not null && (request.MaxUses < 1 || request.MaxUses > 1000))
        {
            return "MaxUses 必须在 1 ~ 1000 之间";
        }
        if (request.RequestId is not null && (string.IsNullOrWhiteSpace(request.RequestId) || request.RequestId.Length > 128))
        {
            return "RequestId 为空白或超过 128 字符";
        }
        return null;
    }

    private bool TryGetExistingDecision(AskRequest request, out Decision decision)
    {
        lock (_gate)
        {
            if (request.RequestId is not null && _decisions.TryGetValue(request.RequestId, out decision!))
            {
                // 幂等命中：审计记 Cached = true（4.10 第 3 条）。
                RecordIdempotentHit(request, decision);
                return true;
            }
        }
        decision = null!;
        return false;
    }

    private bool TryPermitCache(AskRequest request, out Decision decision)
    {
        decision = null!;
        if (_runtime.Permits.TryGetActivePermit(
                request.Action, Matching.Normalize(request.Target), request.MatchMode,
                _runtime.Now, out var rid, out _))
        {
            // 4.3 第 4 条：命中已授予许可直接 Allow，不再询问用户；
            // 许可为模块权威计数（6.1.3），命中一次扣减一次；快照取扣减之后的值。
            var granted = _runtime.Permits.Consume(rid, _runtime.Now);
            if (granted is null)
            {
                return false; // 竞态：许可在两步之间被撤销或用尽 → 退回正常裁决路径。
            }
            decision = new Decision(DecisionStatus.Allow, PssCode.Ok, "命中已授予许可", rid, granted);
            RecordCacheHit(request, decision);
            return true;
        }
        return false;
    }

    private void RecordCacheHit(AskRequest request, Decision decision)
    {
        // 幂等映射：同 RequestId 再来直接命中（4.3 第 2 条）。
        var requestId = AssignRequestId(request);
        _runtime.RememberRequest(requestId, request.Action, Matching.Normalize(request.Target));
        lock (_gate)
        {
            _decisions[requestId] = decision;
        }
        if (!_options.AutoRecordDecisions)
        {
            return;
        }
        var audit = _runtime.Audit;
        audit?.TryAppend(new AuditRecord(
            _runtime.ProgramId, request.Action, Matching.Normalize(request.Target),
            AuditDecision.Allow, PssCode.Ok, AuditLayer.Arm,
            detail: "命中已授予许可，未再次询问用户",
            requestId: decision.RequestId,
            cached: true));
    }

    private Decision Finish(AskRequest request, Decision decision)
    {
        CommitDecision(request, decision);
        return decision;
    }

    private void CommitDecision(AskRequest request, Decision decision)
    {
        var requestId = AssignRequestId(request);
        _runtime.RememberRequest(requestId, request.Action, Matching.Normalize(request.Target));

        lock (_gate)
        {
            _decisions[requestId] = decision;
        }

        if (_options.AutoRecordDecisions)
        {
            var auditDecision = decision.Status switch
            {
                DecisionStatus.Allow => AuditDecision.Allow,
                DecisionStatus.Deny => AuditDecision.Deny,
                _ => AuditDecision.Ask,
            };
            var audit = _runtime.Audit;
            audit?.TryAppend(new AuditRecord(
                _runtime.ProgramId, request.Action, Matching.Normalize(request.Target),
                auditDecision, decision.Code, AuditLayer.Arm,
                detail: $"申报裁决：{decision.Detail}",
                requestId: requestId,
                cached: false));
        }
    }

    private void RecordIdempotentHit(AskRequest request, Decision decision)
    {
        if (!_options.AutoRecordDecisions)
        {
            return;
        }
        var audit = _runtime.Audit;
        audit?.TryAppend(new AuditRecord(
            _runtime.ProgramId, request.Action, Matching.Normalize(request.Target),
            decision.Status switch { DecisionStatus.Allow => AuditDecision.Allow, DecisionStatus.Deny => AuditDecision.Deny, _ => AuditDecision.Ask },
            decision.Code, AuditLayer.Arm,
            detail: "重复申报，命中幂等缓存",
            requestId: decision.RequestId,
            cached: true));
    }
}
