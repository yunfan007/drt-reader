using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 用户数据与隐私（PRIV）：读文档库 / 上报。
/// <para><b>本类别未覆盖的方向</b>：通讯录与日历（PRIV-02）、浏览器数据（PRIV-03）、
/// 崩溃上报（PRIV-05）、其它程序数据目录（PRIV-06）——本程序不使用，理由同上。</para>
/// </summary>
public sealed class SafePrivacy
{
    /// <summary>枚举用户库目录中的文件（PRIV-01）。取代对文档库目录的直接 <c>Directory.GetFiles</c>。</summary>
    public SafeResult<string[]> EnumerateUserLibrary(string directory, string searchPattern = "*", string? reason = null)
        => SafeExecutor.Run("PRIV-01", directory, Reason(reason, "列出用户库中的文件"),
            () => Directory.GetFiles(directory, searchPattern), MatchMode.PathPrefix);

    /// <summary>读取用户库中的文本文件（PRIV-01）。</summary>
    public SafeResult<string> ReadUserDocument(string path, string? reason = null)
        => SafeExecutor.Run("PRIV-01", path, Reason(reason, "读取用户文档"),
            () => File.ReadAllText(path), MatchMode.Exact);

    /// <summary>
    /// 上报使用统计（PRIV-04）。
    /// <para>本实现<b>不发起任何网络连接</b>：上报内容只落到审计记录（detail 内），
    /// 与 3.1「最小采集」一致——审计只记敏感行为本身，不记输入内容或屏幕内容。
    /// 真正的外发需经 NET 类别（本实现未覆盖，见 <see cref="SafeRuntime"/> 的类型族说明）。</para>
    /// </summary>
    public SafeResult ReportTelemetry(string summary, string? reason = null)
        => SafeExecutor.Run("PRIV-04", "telemetry", Reason(reason, "上报使用统计"),
            () => { /* 记录即上报：见类注释，本实现不发起网络连接 */ }, MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
