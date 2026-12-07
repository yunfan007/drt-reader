using System;

namespace Perisc.Safety;

/// <summary>
/// 模块四（SRT）无返回值的操作结果（PSS 标准 5.4 ④）。
/// <para>
/// 与模块一的 <see cref="PssResult"/> 同构：业务结果一律由返回值表达，不抛异常；
/// <see cref="Executed"/> 明确区分「已获许可并执行」与「未执行」——
/// 3.8 ③ 要求裁决为 deny、超时或模块不可用时一律<b>不执行</b>，本字段是该要求的可核验出口。
/// </para>
/// </summary>
public sealed class SafeResult
{
    public SafeResult(PssCode code, string detail, bool executed, string? requestId = null)
    {
        Code = code;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
        Executed = executed;
        RequestId = requestId;
    }

    public PssCode Code { get; internal set; }
    public string Detail { get; internal set; }

    /// <summary>敏感动作是否真的被执行；false 表示未执行（3.8 ③ 的同失败语义）。</summary>
    public bool Executed { get; internal set; }

    /// <summary>本次申报的标识，便于与审计记录对齐。</summary>
    public string? RequestId { get; internal set; }

    public bool Ok => Code == PssCode.Ok;
}

/// <summary>
/// 模块四（SRT）带返回值的操作结果（PSS 标准 5.4 ④）。
/// 未执行时 <see cref="Value"/> 恒为该类型的默认值，调用方不应把它当作有效结果使用。
/// </summary>
public sealed class SafeResult<T>
{
    public SafeResult(PssCode code, string detail, T? value, bool executed, string? requestId = null)
    {
        Code = code;
        Detail = detail ?? throw new ArgumentNullException(nameof(detail));
        Value = value;
        Executed = executed;
        RequestId = requestId;
    }

    public PssCode Code { get; internal set; }
    public string Detail { get; internal set; }

    /// <summary>执行产出；仅当 <see cref="Executed"/> 为 true 时有效。</summary>
    public T? Value { get; internal set; }

    /// <summary>敏感动作是否真的被执行。</summary>
    public bool Executed { get; internal set; }

    public string? RequestId { get; internal set; }

    public bool Ok => Code == PssCode.Ok;
}
