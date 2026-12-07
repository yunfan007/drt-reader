namespace Prt.Prta.Engine.Runtime;

/// <summary>一次事件调用的结果（15.9）：成功即已并入会话，失败时会话状态未变。</summary>
/// <param name="Ok">是否成功。</param>
/// <param name="Error">失败原因（<c>E_UI</c> / <c>E_SIGNATURE</c> / 处理器抛出的任何错误码）。</param>
public sealed record PrtaEventResult(bool Ok, PrtaRunError? Error)
{
    public static PrtaEventResult Success() => new(true, null);

    public static PrtaEventResult Failure(PrtaRunError error) => new(false, error);

    /// <summary>15.11.3 的显示形态。</summary>
    public string DisplayText => Error?.DisplayText ?? string.Empty;
}
