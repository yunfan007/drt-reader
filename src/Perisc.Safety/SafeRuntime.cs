using System;

namespace Perisc.Safety;

/// <summary>
/// 模块四：安全运行时（SRT，Safe RunTime）的类型族入口（PSS 标准 3.8、5.4）。
/// <para>
/// 做什么：为九类敏感行为提供<b>语义等价</b>的替代函数，使「申报」被焊进接口形状——
/// 调用 SRT 的函数即完成「申报 → 裁决 → 执行 → 审计」四步（3.8、5.4 ②）。
/// </para>
/// <para>
/// 不做什么（3.8）：不提供语言标准库没有的敏感能力，不扩大可达范围，
/// 不成为绕过申报或拦截的通道；<b>不签发许可</b>——许可的唯一权威是模块一（3.9 ①）。
/// </para>
/// </summary>
public static partial class SafeRuntime
{
    private static SafetyClient? s_client;
    private static readonly object s_gate = new();

    /// <summary>文件系统（FS）：创建 / 写入 / 删除 / 改名与移动 / 目录枚举 / 符号链接创建。</summary>
    public static SafeFile File { get; } = new SafeFile();

    /// <summary>进程与系统（PROC）：起子进程 / 结束进程 / 加载原生库 / 计划任务与自启。</summary>
    public static SafeProcess Process { get; } = new SafeProcess();

    /// <summary>
    /// 配置与注册表（CFG）：写系统配置 / 注册表 / 文件关联 / 环境变量。
    /// <para><b>平台特定</b>：注册表类成员依赖 Windows 注册表 API（HKCU），非 Windows 上按执行失败返回。</para>
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static SafeConfig Config { get; } = new SafeConfig();

    /// <summary>外设与媒体（DEV）：摄像头 / 麦克风 / 截屏 / 剪贴板 / 位置。</summary>
    public static SafeDevice Device { get; } = new SafeDevice();

    /// <summary>凭据与密钥（CRED）：读凭据存储 / 读写私钥 / 加解密用户数据。</summary>
    public static SafeCredential Credential { get; } = new SafeCredential();

    /// <summary>代码执行与反射（CODE）：动态编译 / 反射非公开成员 / 反序列化 / 加载程序集。</summary>
    public static SafeCode Code { get; } = new SafeCode();

    /// <summary>用户数据与隐私（PRIV）：读文档与媒体库 / 通讯录与日历 / 浏览器数据 / 上报。</summary>
    public static SafePrivacy Privacy { get; } = new SafePrivacy();

    /// <summary>资源占用（RES）：后台常驻 / 密集计算。</summary>
    public static SafeResource Resource { get; } = new SafeResource();

    /// <summary>
    /// 类型族共用的模块一客户端（进程内唯一）。
    /// <para>
    /// 为何缓存实例而不是每次 <see cref="SafetyClient.Create"/>：许可池与审计存储由
    /// <see cref="SafetyEnvironment"/> 持有共享，但每次 Create 会多记一份持有
    /// （D-12：最后一份持有归还才拆除审计存储）。类型族在进程内只取一份，
    /// 避免高频调用把持有计数撑成泄漏。
    /// </para>
    /// </summary>
    internal static SafetyClient Client
    {
        get
        {
            lock (s_gate)
            {
                return s_client ??= SafetyClient.Create();
            }
        }
    }

    /// <summary>
    /// 由宿主注入共享客户端（3.9 ② 的兑现点）。
    /// <para>
    /// 为什么必须由宿主注入：模块一（ARM）是许可的<b>唯一权威</b>，SRT 与模块二对同一次行为的表态
    /// 必须源自同一次 ARM 裁决，也就是共用同一许可池。若 SRT 自起一份客户端，
    /// 宿主发的许可 SRT 认不到，同一行为会出现「宿主说允许、SRT 说拒绝」的自相矛盾，
    /// 且 SRT 没有界面宿主时会一律 fail-closed——程序连自己的配置都读不出来。
    /// </para>
    /// <para>
    /// 传入 null 表示交回默认行为：下次访问时按默认配置重建一份（用于宿主退出时解绑，
    /// 避免类型族长期持有一个已 Dispose 的客户端）。
    /// </para>
    /// </summary>
    internal static void SetClient(SafetyClient? client)
    {
        lock (s_gate)
        {
            s_client = client;
        }
    }
}

