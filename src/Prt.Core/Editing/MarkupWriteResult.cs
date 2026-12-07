using System.Globalization;
using System.Text;
using Prt.Core.Rendering;

namespace Prt.Core.Editing;

/// <summary>写回结果。失败时 <see cref="FailureReason"/> 为可直接展示给用户的中文原因。</summary>
public sealed class MarkupWriteResult
{
    private MarkupWriteResult(bool success, string markup, string failureReason, string note)
    {
        Success = success;
        Markup = markup;
        FailureReason = failureReason;
        Note = note;
    }

    /// <summary>是否写回成功。</summary>
    public bool Success { get; }

    /// <summary>写回成功时的 PRT 行内标记文本；失败时为空串。</summary>
    public string Markup { get; }

    /// <summary>失败原因（中文，可直接展示）。</summary>
    public string FailureReason { get; }

    /// <summary>
    /// 成功但**做了降级**时的说明（中文，可直接展示）：目前只有一种情形——
    /// 行首标记无法转义，改用行内代码保住字面写法。为空串表示没有降级。
    /// </summary>
    public string Note { get; }

    public static MarkupWriteResult Ok(string markup) => new(true, markup, string.Empty, string.Empty);

    public static MarkupWriteResult Ok(string markup, string note) => new(true, markup, string.Empty, note);

    public static MarkupWriteResult Fail(string reason) => new(false, string.Empty, reason, string.Empty);
}
