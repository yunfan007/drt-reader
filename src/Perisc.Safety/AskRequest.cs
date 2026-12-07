using System;

namespace Perisc.Safety;

/// <summary>申报请求（4.7）：Action 取 3.6 的行为编号。</summary>
public sealed class AskRequest
{
    public AskRequest(string action, string target, string reason,
                      MatchMode matchMode = MatchMode.Exact,
                      TimeSpan? ttl = null,
                      string? requestId = null,
                      int? maxUses = null)
    {
        Action = action ?? throw new ArgumentNullException(nameof(action));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        Reason = reason ?? throw new ArgumentNullException(nameof(reason));
        MatchMode = matchMode;
        Ttl = ttl;
        RequestId = requestId;
        MaxUses = maxUses;
    }

    /// <summary>3.6 的行为编号，如 "FS-02"。</summary>
    public string Action { get; internal set; }

    /// <summary>对象文本，如 "~/Documents/报告.prt"。</summary>
    public string Target { get; internal set; }

    /// <summary>面向用户的一句话。</summary>
    public string Reason { get; internal set; }

    /// <summary>匹配模式；默认精确匹配（3.3）。</summary>
    public MatchMode MatchMode { get; internal set; }

    /// <summary>期望有效时长；null 表示单次。</summary>
    public TimeSpan? Ttl { get; internal set; }

    /// <summary>幂等键；null 时由模块生成并回填。</summary>
    public string? RequestId { get; internal set; }

    /// <summary>有效期内允许次数。</summary>
    public int? MaxUses { get; internal set; }
}
