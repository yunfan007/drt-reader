namespace Prt.Installer.Install;

/// <summary>运行时的携带策略：决定安装包要不要吃 160 MB 便携运行时。</summary>
public enum RuntimeMode
{
    /// <summary>系统有可用的 .NET 8 桌面运行时就复用，没有才释放便携运行时并写 DOTNET_ROOT。</summary>
    Automatic,

    /// <summary>始终释放便携运行时（面向确定要离网交付的场景）。</summary>
    AlwaysPortable,

    /// <summary>只使用系统运行时，绝不携带（安装包最小，但目标机必须先有 .NET）。</summary>
    SystemOnly,
}
