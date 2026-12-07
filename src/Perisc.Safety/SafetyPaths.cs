using System;
using System.IO;

namespace Perisc.Safety;

/// <summary>
/// PSS 安全模块的落点（6.1.6 审计记录 / 6.1.5 误报白名单 / 6.2.1 宿主启动器存储）：
/// 一律落在<b>程序所在文件夹</b>下的 <c>安全\</c> 里，与程序的其它运行期数据同处
/// （设置、会话、授权、异常日志见 <c>Prt.App</c> 的 <c>PortableStorage</c>）。
/// <para>
/// <b>为什么不再落 %LOCALAPPDATA%（2026-09-30 修正）</b>：
/// </para>
/// <list type="number">
/// <item><b>便携</b>：本程序其余运行期数据只认程序目录，绿色部署整目录拷走即可；
/// 把安全日志单独落在用户配置目录，会让「整目录拷走」缺一块，也让同一台机器上的
/// 多份副本互相串数据（同一用户跑两份阅读器，审计会混进同一个文件）。</item>
/// <item><b>可用性（实测教训）</b>：程序若被放在带「低完整性」标记的目录里，进程会以
/// 低完整性启动，按 Windows 的「禁止向上写」规则<b>写不进</b> <c>%LOCALAPPDATA%</c>。
/// 启动器因此在启动第一步写事件日志时抛 <c>UnauthorizedAccessException</c>，
/// 表现是「双击没反应 / 已停止工作」，而原因完全看不到（3.4 要防的静默失败）。
/// 落点与程序同处一个目录后，写自己的目录始终被允许。</item>
/// </list>
/// <para>
/// <b>权限口径（与 6.1.6 / 6.2.1 的要求对齐）</b>：这两条要求的是「仅当前用户可写、可读，
/// <b>不得</b>放宽为全机可写」。本程序的安装形态是<b>按用户安装</b>
/// （默认 <c>%LOCALAPPDATA%\DRT Reader</c>），程序目录本身即仅当前用户可写；
/// 绿色部署时把目录放在自己的用户目录下同样成立。
/// <b>代价</b>：若把程序放进全机可写的目录（例如人人可写的共享目录），该条不再成立——
/// 这一点已记入《行为清单》，是本落点唯一的取舍。
/// </para>
/// <para>
/// 落点全部经本类取得，别在别处再拼路径：安全数据分散在多个程序集
/// （<c>AuditStore</c> / <c>WhitelistStore</c> / <c>GuardStore</c>）里，
/// 落点必须只有一处定义，否则「搬到程序目录」这类修正在一半的地方生效。
/// </para>
/// </summary>
public static class SafetyPaths
{
    /// <summary>程序所在文件夹（与可执行文件同级）。</summary>
    public static string ProgramDirectory => AppContext.BaseDirectory;

    /// <summary>安全数据根目录：<c>&lt;程序目录&gt;\安全</c>（与随包的《行为清单》同处）。</summary>
    public static string DataDirectory => Path.Combine(ProgramDirectory, "安全");

    /// <summary>审计记录目录（6.1.6）：<c>&lt;程序目录&gt;\安全\审计</c>。</summary>
    public static string AuditDirectory => Path.Combine(DataDirectory, "审计");

    /// <summary>误报白名单文件（6.1.5）：<c>&lt;程序目录&gt;\安全\白名单\whitelist-&lt;程序标识&gt;.json</c>。</summary>
    /// <param name="programId">接入程序标识（一个标识一个文件）。</param>
    public static string WhitelistPath(string programId)
        => Path.Combine(DataDirectory, "白名单", "whitelist-" + programId + ".json");

    /// <summary>宿主启动器存储目录（6.2.1）：<c>&lt;程序目录&gt;\安全\守护</c>。</summary>
    public static string GuardDirectory => Path.Combine(DataDirectory, "守护");
}
