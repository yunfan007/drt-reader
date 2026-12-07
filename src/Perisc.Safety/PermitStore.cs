using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Perisc.Safety;

/// <summary>
/// 许可存储（6.1.3，规范性）：权威计数在模块；单次许可（MaxUses=null）首次 Allow 后即用尽；
/// 过期判定用运行时的 Now()（含时钟回拨保护）；撤销/到期/用尽触发 PermitChanged。
/// </summary>
internal sealed class PermitStore
{
    // 4.2 / 4.7 类型约定：一律普通类，不用 record / required / init（required 虽是编译期特性，
    // 不属反射可见的成员属性，但明文禁止即不得使用）。
    private sealed class Entry
    {
        public PermitScope Scope = null!;
        public string KeyAction = string.Empty;
        public string KeyTarget = string.Empty;
        public MatchMode KeyMode;
        public bool SingleUse;
    }

    private readonly object _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private readonly Dictionary<string, Entry> _byRequestId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _keyToRequestId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Action, string Target)> _requestFacts = new(StringComparer.Ordinal);

    /// <summary>构造：取时点由运行时注入（不再于内部直接读系统时间）。</summary>
    public PermitStore(Func<DateTimeOffset> now) => _now = now;

    /// <summary>许可被撤销/到期/用尽（6.1.4）；由 SafetyClient 转发为 PermitChanged。</summary>
    public event EventHandler<PermitChangedEventArgs>? PermitEnded;

    /// <summary>当前有效许可数。</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _byRequestId.Count;
            }
        }
    }

    /// <summary>是否已有该 (Action + Target + MatchMode) 的有效许可（4.3 第 4 条缓存命中）。</summary>
    public bool TryGetActivePermit(string action, string target, MatchMode mode, Func<DateTimeOffset> now, out string requestId, out PermitScope? scope)
    {
        var found = false;
        var rid = string.Empty;
        PermitScope? snapshot = null;
        List<PermitChangedEventArgs>? ended;
        lock (_gate)
        {
            // 先惰性清理过期项（清理本身只改内存状态，事件留到锁外发）。
            ended = ExpireLocked(now());

            if (_keyToRequestId.TryGetValue(Key(action, target, mode), out var key) &&
                _byRequestId.TryGetValue(key, out var entry))
            {
                rid = key;
                snapshot = CloneScope(entry.Scope);
                found = true;
            }
        }

        RaiseEnded(ended);
        requestId = rid;
        scope = snapshot;
        return found;
    }

    /// <summary>按 requestId 查状态；未知/失效返回 Deny + null（6.1.2，不返回 null、不抛异常）。</summary>
    public RequestStatus QueryStatus(string requestId, Func<DateTimeOffset> now)
    {
        RequestStatus status;
        List<PermitChangedEventArgs>? ended;
        lock (_gate)
        {
            ended = ExpireLocked(now());
            status = _byRequestId.TryGetValue(requestId, out var entry)
                ? new RequestStatus(requestId, DecisionStatus.Allow, CloneScope(entry.Scope))
                : new RequestStatus(requestId, DecisionStatus.Deny, null);
        }

        RaiseEnded(ended);
        return status;
    }

    /// <summary>登记新许可。超过 64 项（12.2）返回 false（由调用方返回 Limit）。</summary>
    public bool TryAdd(string requestId, string action, string target, MatchMode mode, PermitScope scope, bool singleUse)
    {
        lock (_gate)
        {
            if (_byRequestId.Count >= 64)
            {
                return false;
            }

            var entry = new Entry
            {
                Scope = scope,
                KeyAction = action,
                KeyTarget = target,
                KeyMode = mode,
                SingleUse = singleUse,
            };
            _byRequestId[requestId] = entry;
            _keyToRequestId[Key(action, target, mode)] = requestId;
            _requestFacts[requestId] = (action, target);
            return true;
        }
    }

    /// <summary>许可获得 Allow（含缓存命中）后扣减 1（6.1.3）；用尽即移除并触发事件。</summary>
    /// <returns>扣减后的许可范围快照；未知 id 返回 null。</returns>
    public PermitScope? Consume(string requestId, Func<DateTimeOffset> now)
    {
        PermitChangedEventArgs? ended = null;
        PermitScope? snapshot = null;
        lock (_gate)
        {
            if (_byRequestId.TryGetValue(requestId, out var entry))
            {
                entry.Scope.RemainingUses -= 1;
                snapshot = CloneScope(entry.Scope);
                if (entry.Scope.RemainingUses <= 0)
                {
                    RemoveLocked(requestId, entry);
                    ended = new PermitChangedEventArgs(requestId, DecisionStatus.Deny);
                }
            }
        }
        if (ended is not null)
        {
            RaiseEnded(ended);
        }
        return snapshot;
    }

    /// <summary>撤销许可（6.1.3）：生效后立即失效并触发事件；未知 id 为幂等 no-op。</summary>
    public bool Revoke(string requestId, Func<DateTimeOffset> now)
    {
        PermitChangedEventArgs? ended = null;
        bool existed;
        lock (_gate)
        {
            existed = _byRequestId.TryGetValue(requestId, out var entry);
            if (existed)
            {
                RemoveLocked(requestId, entry!);
                ended = new PermitChangedEventArgs(requestId, DecisionStatus.Deny);
            }
        }
        if (ended is not null)
        {
            RaiseEnded(ended);
        }
        return existed;
    }

    public void RememberRequest(string requestId, string action, string target)
    {
        lock (_gate)
        {
            _requestFacts[requestId] = (action, target);
        }
    }

    public (string Action, string Target) LookupRequest(string requestId)
    {
        lock (_gate)
        {
            if (_requestFacts.TryGetValue(requestId, out var fact))
            {
                return fact;
            }
        }
        return (string.Empty, string.Empty);
    }

    /// <summary>清空全部许可（模块界面撤销全部；Dispose 不得撤销许可，此方法仅供界面）。</summary>
    public void RevokeAll(Func<DateTimeOffset> now)
    {
        List<PermitChangedEventArgs> ended = new();
        lock (_gate)
        {
            foreach (var rid in new List<string>(_byRequestId.Keys))
            {
                if (_byRequestId.TryGetValue(rid, out var entry))
                {
                    RemoveLocked(rid, entry);
                    ended.Add(new PermitChangedEventArgs(rid, DecisionStatus.Deny));
                }
            }
        }
        foreach (var e in ended)
        {
            RaiseEnded(e);
        }
    }

    public IEnumerable<PermitScope> Snapshot()
    {
        List<PermitScope> list;
        List<PermitChangedEventArgs>? ended;
        lock (_gate)
        {
            ended = ExpireLocked(_now());
            list = new List<PermitScope>(_byRequestId.Count);
            foreach (var entry in _byRequestId.Values)
            {
                list.Add(CloneScope(entry.Scope));
            }
        }

        RaiseEnded(ended);
        return list;
    }

    /// <summary>带 requestId 的许可快照（模块管理界面展示 / 撤销用）。</summary>
    public IReadOnlyList<(string RequestId, PermitScope Scope)> SnapshotWithIds()
    {
        List<(string, PermitScope)> list;
        List<PermitChangedEventArgs>? ended;
        lock (_gate)
        {
            ended = ExpireLocked(_now());
            list = new List<(string, PermitScope)>(_byRequestId.Count);
            foreach (var (rid, entry) in _byRequestId)
            {
                list.Add((rid, CloneScope(entry.Scope)));
            }
        }

        RaiseEnded(ended);
        return list;
    }

    // ───────────────────────────── 内部 ─────────────────────────────

    private static string Key(string action, string target, MatchMode mode) => action + "\u0001" + target + "\u0001" + mode;

    /// <summary>
    /// 交出许可范围的**快照**（6.1.3）：权威计数保存在模块内部（<c>Entry.Scope</c>），
    /// 归还给调用方的必须是调用时刻的值，否则调用方持有的 <c>Decision.Scope</c> 会在后续
    /// 扣减中被悄悄改写（4.7 的「对外只读」在语义上被绕过）。
    /// <para>
    /// 为什么叫 <c>CloneScope</c> 而不叫 <c>Copy</c>：本方法在 <c>_gate</c> 内被多处调用，
    /// 而 D-28 的静态检查按<b>方法名</b>沿一跳调用链判断「锁内是否触达磁盘」——
    /// 模块四的 <c>SafeFile.Copy</c>（真的调 <c>File.Copy</c>）一旦与它同名，
    /// 这些锁就会被误判成"锁内做磁盘 I/O"。改名消除这次同名碰撞；
    /// 顺带这个名字也更准：它交出的是范围快照，不是文件复制。
    /// </para>
    /// </summary>
    internal static PermitScope CloneScope(PermitScope scope)
        => new(scope.Action, scope.Target, scope.MatchMode, scope.ExpiresAt, scope.RemainingUses);

    /// <summary>
    /// 清理已过期的许可（**调用方须已持 <c>_gate</c>**）。
    /// <para>
    /// 只做状态变更、**不触发事件**，把被移除的许可作为返回值交出去，
    /// 由调用方在锁外统一触发 <see cref="PermitEnded"/>。
    /// </para>
    /// <para>
    /// 这一点是本次改造修正的：原实现在本方法内部直接 <c>RaiseEnded</c>，
    /// 而本方法又总是由 <c>TryGetActivePermit</c> / <c>QueryStatus</c> / <c>Snapshot</c> /
    /// <c>SnapshotWithIds</c> 在 <c>_gate</c> 内调用——于是事件实际是**持锁触发**的。
    /// 订阅方若在自己的回调里回头查许可（非常自然的写法），就会撞上不可重入的 <c>lock</c>。
    /// </para>
    /// </summary>
    private List<PermitChangedEventArgs>? ExpireLocked(DateTimeOffset now)
    {
        List<PermitChangedEventArgs>? ended = null;
        List<string>? dead = null;
        foreach (var (rid, entry) in _byRequestId)
        {
            if (now >= entry.Scope.ExpiresAt)
            {
                (dead ??= new List<string>()).Add(rid);
                (ended ??= new List<PermitChangedEventArgs>()).Add(new PermitChangedEventArgs(rid, DecisionStatus.Deny));
            }
        }
        if (dead is not null)
        {
            foreach (var rid in dead)
            {
                RemoveLocked(rid, _byRequestId[rid]);
            }
        }
        return ended;
    }

    private void RemoveLocked(string requestId, Entry entry)
    {
        _byRequestId.Remove(requestId);
        _keyToRequestId.Remove(Key(entry.KeyAction, entry.KeyTarget, entry.KeyMode));
    }

    /// <summary>批量触发（锁外）：<see cref="ExpireLocked"/> 交回来的清理结果在这里统一发出去。</summary>
    private void RaiseEnded(List<PermitChangedEventArgs>? ended)
    {
        if (ended is null)
        {
            return;
        }
        foreach (var e in ended)
        {
            RaiseEnded(e);
        }
    }

    private void RaiseEnded(PermitChangedEventArgs e)
    {
        var handler = PermitEnded;
        // 6.1.4：不得在持锁状态或裁决调用栈内同步触发。
        // 本类的调用点已全部保证：状态变更在 _gate 内、事件在 _gate 外（由调用方统一发出）。
        handler?.Invoke(this, e);
    }
}
