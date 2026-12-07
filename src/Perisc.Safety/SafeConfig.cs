using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 配置与注册表（CFG）：写系统配置 / 注册表 / 文件关联 / 环境变量。
/// 每个函数完成「申报 → 裁决 → 执行 → 审计」四步，返回结构化结果，不抛异常。
/// <para><b>平台特定</b>：本类的注册表类成员依赖 Windows 注册表 API（HKCU），
/// 已按平台标注；非 Windows 上调用会按执行失败返回，不会静默成功。</para>
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class SafeConfig
{
    /// <summary>
    /// 写入注册表值（CFG-01）。
    /// <para><b>平台特定实现</b>：Windows 注册表；非 Windows 上不可用，按执行失败返回。</para>
    /// </summary>
    public SafeResult SetRegistryValue(string keyPath, string valueName, object value, string? reason = null)
        => SafeExecutor.Run("CFG-01", "registry:" + keyPath + "\\" + valueName,
            Reason(reason, "写入注册表 " + valueName),
            () =>
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(keyPath);
                if (key is null)
                {
                    throw new InvalidOperationException("无法创建注册表项：" + keyPath);
                }
                key.SetValue(valueName, value);
            }, MatchMode.PathPrefix);

    /// <summary>
    /// 修改文件关联或协议处理器（CFG-02）。
    /// <para><b>平台特定实现</b>：写入 HKCU 的 <c>Software\Classes</c>；仅当前用户生效，不需要管理员权限。</para>
    /// </summary>
    public SafeResult SetFileAssociation(string extension, string progId, string? reason = null)
        => SafeExecutor.Run("CFG-02", "assoc:" + extension, Reason(reason, "关联扩展名 " + extension),
            () =>
            {
                if (extension.Length == 0 || extension[0] != '.')
                {
                    throw new ArgumentException("扩展名必须以点开头：" + extension, nameof(extension));
                }
                using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + extension);
                if (key is null)
                {
                    throw new InvalidOperationException("无法创建文件关联项：" + extension);
                }
                key.SetValue(string.Empty, progId);
            }, MatchMode.Exact);

    /// <summary>持久化环境变量（CFG-03）。取代 <c>Environment.SetEnvironmentVariable</c> 的用户级持久化写法。</summary>
    public SafeResult SetEnvironmentVariable(string name, string value, string? reason = null)
        => SafeExecutor.Run("CFG-03", "env:" + name, Reason(reason, "设置环境变量 " + name),
            () => Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User),
            MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
