using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 外设与媒体（DEV）：剪贴板读取 / 写入。
/// <para>
/// <b>本类别未覆盖的方向</b>：摄像头（DEV-01）、麦克风（DEV-02）、屏幕捕获（DEV-03）、
/// USB/串口（DEV-06）、打印机（DEV-07）、位置（DEV-08）——本程序不使用这些能力，
/// 按 3.8「未覆盖的类别不触发 10.4.4 的封顶」，但若日后使用仍需履行 4.4 的申报义务
/// （须另行补齐函数，不得直接改调 BCL）。
/// </para>
/// </summary>
public sealed class SafeDevice
{
    /// <summary>
    /// 读取剪贴板文本（DEV-04）。取代 <c>Clipboard.GetText</c>。
    /// <para>
    /// <b>两种"没有文本"必须分开</b>：<see cref="SafeResult{T}.Value"/> 为 <c>null</c> 表示剪贴板里
    /// 根本没有文本格式（调用方应放弃粘贴，不要拿空串去覆盖选区）；为 <c>string.Empty</c>
    /// 表示确实有一段空文本。平台 API 本身就是这么区分的，本函数原样保留——
    /// 否则调用方为了分辨这两件事只能再申报一次「剪贴板是否含文本」，
    /// 而两次申报在单次许可下会变成两次弹窗（4.3.1 的分组去重只在同批次内生效）。
    /// </para>
    /// </summary>
    public SafeResult<string?> GetClipboardText(string? reason = null)
        => SafeExecutor.Run<string?>("DEV-04", "clipboard", Reason(reason, "读取剪贴板文本"),
            () => WindowsClipboard.GetText(), MatchMode.Exact);

    /// <summary>写入剪贴板文本（DEV-05）。取代 <c>Clipboard.SetText</c>。</summary>
    public SafeResult SetClipboardText(string text, string? reason = null)
        => SafeExecutor.Run("DEV-05", "clipboard", Reason(reason, "写入剪贴板文本"),
            () => WindowsClipboard.SetText(text), MatchMode.Exact);

    /// <summary>剪贴板是否含文本（DEV-04）。取代 <c>Clipboard.ContainsText</c>。</summary>
    public SafeResult<bool> ClipboardContainsText(string? reason = null)
        => SafeExecutor.Run("DEV-04", "clipboard", Reason(reason, "检查剪贴板是否含文本"),
            () => WindowsClipboard.ContainsText(), MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
