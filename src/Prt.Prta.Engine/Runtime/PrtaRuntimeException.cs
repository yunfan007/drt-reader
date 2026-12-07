namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 求值阶段的失败（21.4），携带附录 C 的错误码。
/// <para>
/// 它是**异常**而不是返回值，因为一个失败会穿过任意深的表达式与嵌套指令；
/// 但解释器在最外层把它捕获成 <see cref="PrtaRunError"/>，绝不向调用方抛出——
/// 文档里的错误不得变成宿主的崩溃（15.11.3 要求「显示错误码与错误信息」）。
/// </para>
/// </summary>
public sealed class PrtaRuntimeException : Exception
{
    /// <summary>用错误码与通俗描述构造。</summary>
    public PrtaRuntimeException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>附录 C 的错误码，如 <c>E_NUM</c> / <c>E_TYPE</c> / <c>E_OUTPUT</c>。</summary>
    public string Code { get; }
}
