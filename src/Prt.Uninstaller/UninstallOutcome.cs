using Prt.Installer.Install;
using Prt.Uninstaller.Platform;

namespace Prt.Uninstaller;

public sealed class UninstallOutcome
{
    public string InstallDirectory { get; init; } = string.Empty;

    // 这三个是"执行体边走边填的进度"，不是构造时定死的初值——用普通 set，
    // 硬套 init 只会让调用方不得不用局部中转变量绕一圈。
    public bool ClosedRunningInstances { get; set; }
    public bool RuntimeRolledBack { get; set; }
    public bool DirectoryRemoved { get; set; }
}
