using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 资源占用（RES）：后台常驻 / 密集计算。
/// 这两项在 4.6 中的默认裁决为 <c>ask</c>（交用户决定），因此本类的函数主要用于
/// 「事前申报并获准」，而非替代某个 BCL 调用——调用方应据返回值决定是否进入该模式。
/// </summary>
public sealed class SafeResource
{
    /// <summary>声明进入长时间后台常驻（RES-01）；返回 Ok 方可常驻。</summary>
    public SafeResult BeginBackgroundResidency(string reason)
        => SafeExecutor.Run("RES-01", "process:background", Reason(reason, "进入后台常驻"),
            () => { /* 申报即义务：获准后由调用方自行维持常驻 */ }, MatchMode.Exact);

    /// <summary>声明进入密集计算（RES-02）；返回 Ok 方可开始。</summary>
    public SafeResult BeginIntensiveCompute(string scope, string reason)
        => SafeExecutor.Run("RES-02", "compute:" + scope, Reason(reason, "开始密集计算"),
            () => { /* 同上：获准后由调用方自行执行计算 */ }, MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
