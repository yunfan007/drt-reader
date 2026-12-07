using System.Text;
using System.Text.Json;

namespace Perisc.Safety.SafeGuard;

/// <summary>
/// 线上错误码全集（PSS 标准 4.8，10 值）：<c>error.code</c> **必须**与 PssCode 同名，
/// 不得自造（5.2 第 ⑨ 条，否则 7.5 的 P.7 无法通过）。
/// 守护服务是独立进程、不引用 C# 绑定库，故在此以常量显式写出线上拼写。
/// </summary>
public static class GuardCode
{
    public const string Ok = "Ok";
    public const string NoModule = "NoModule";
    public const string Denied = "Denied";
    public const string Timeout = "Timeout";
    public const string BadArg = "BadArg";
    public const string AuditUnavailable = "AuditUnavailable";
    public const string GuardUnavailable = "GuardUnavailable";
    public const string Limit = "Limit";
    public const string ApiMismatch = "ApiMismatch";
    public const string Internal = "Internal";
}
