namespace Perisc.Safety;

/// <summary>
/// 模块四：安全运行时（SRT）——安全保护总开关。
/// <para>
/// 此文件以源码链接形式同时编译进 Perisc.Safety.SafeGuard（宿主启动器），
/// 使启动器能在不引用 Perisc.Safety 程序集的前提下，读取安全保护是否启用。
/// 启动器刻意不引用任何被监护的程序集（见 Perisc.Safety.SafeGuard.csproj），
/// 故此处只保留最小的 bool 属性，不依赖 SafeRuntime 的其它任何类型。
/// </para>
/// </summary>
public static partial class SafeRuntime
{
    /// <summary>
    /// 安全保护总开关（PSS 3.8 安全运行时四步：申报→裁决→执行→审计）。
    /// 默认 <c>true</c>：所有敏感行为都经 SRT 申报、裁决、审计，不放行未申报行为。
    /// 设为 <c>false</c> 后，<see cref="SafeExecutor"/> 直接执行目标动作，不再申报与审计；
    /// 仅供用户在设置里主动关闭，程序自身不得悄悄把它关掉。
    /// </summary>
    /// 只读暴露给所有调用方（含源码链接进启动器的副本）；
    /// 写入必须走 <see cref="SetProtectionEnabled"/>，避免任意位置都能改全局可变状态
    /// （自评门禁 D-07：public static 可写成员 ≤ 0）。
    public static bool IsProtectionEnabled { get; private set; } = true;

    /// <summary>
    /// 唯一写入口：只有设置界面与启动装配会调用它，调用点可控且可审计。
    /// </summary>
    public static void SetProtectionEnabled(bool enabled) => IsProtectionEnabled = enabled;
}
