namespace Prt.Installer.Install;

/// <summary>一次 installation 的全部可选输入。默认即推荐口径。</summary>
public sealed class InstallOptions
{
    public const string DefaultRelativeInstallDirectory = @"%LOCALAPPDATA%\DRT Reader";

    /// <summary>默认安装位置：按用户安装，落在 %LOCALAPPDATA% 下，不需要管理员权限。</summary>
    public static string DefaultInstallDirectory()
    {
        return Environment.ExpandEnvironmentVariables(DefaultRelativeInstallDirectory);
    }

    /// <summary>目标安装目录（用户可在安装选项页改）。</summary>
    public string InstallDirectory { get; set; } = DefaultInstallDirectory();

    /// <summary>关联 .prt / .psr / .mdp 三类文件。</summary>
    public bool AssociateFiles { get; set; } = true;

    /// <summary>资源管理器右键菜单与「打开方式」列表项。</summary>
    public bool ShellMenus { get; set; } = true;

    /// <summary>桌面快捷方式。</summary>
    public bool DesktopShortcut { get; set; } = true;

    /// <summary>随装示例文档与帮助。</summary>
    public bool IncludeSamples { get; set; } = true;

    public RuntimeMode Runtime { get; set; } = RuntimeMode.Automatic;

    public string ProductName { get; } = "DRT 阅读器";
}
