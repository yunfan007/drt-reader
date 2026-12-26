using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Perisc.Safety;

namespace Prt.App.Services;

/// <summary>
/// 可持久化的界面设置。
/// <para>
/// 字段一律用「可空 + 默认值」的宽松定义：配置文件缺失、字段缺失或值非法时都能安全回退，
/// 不会因为手工编辑坏了一行 JSON 就打不开程序。
/// </para>
/// </summary>
public sealed class AppSettings
{
    /// <summary>界面配色是否为深色。</summary>
    public bool InterfaceDark { get; set; }

    /// <summary>预览主题：<c>follow</c> / <c>default</c> / <c>dark</c> / <c>print</c> / <c>accessible</c>。</summary>
    public string PreviewTheme { get; set; } = PreviewThemeFollow;

    /// <summary>缩放（0.5–2.0）。</summary>
    public double Zoom { get; set; } = 1d;

    /// <summary>编辑器长行自动折行。</summary>
    public bool WordWrap { get; set; } = true;

    /// <summary>强制严格模式。</summary>
    public bool StrictMode { get; set; }

    /// <summary>默认显示方式：<c>editor</c> / <c>split</c> / <c>preview</c>。</summary>
    public string DefaultViewMode { get; set; } = ViewModeSplit;

    /// <summary>界面语言：<c>system</c> / <c>zh</c> / <c>en</c>。</summary>
    public string Language { get; set; } = Localizer.SystemDefault;

    /// <summary>上次退出时的窗口宽度（0 表示沿用默认尺寸）。</summary>
    public double WindowWidth { get; set; }

    /// <summary>上次退出时的窗口高度（0 表示沿用默认尺寸）。</summary>
    public double WindowHeight { get; set; }

    /// <summary>上次退出时窗口是否最大化。</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>上次在打开 / 保存 / 导出对话框中使用过的目录；null 表示尚未记录。</summary>
    public string? LastDirectory { get; set; }

    public const double MinWindowWidth = 960d;
    public const double MinWindowHeight = 560d;
    public const double MaxWindowExtent = 10000d;

    /// <summary>启动时是否显示启动界面。</summary>
    public bool ShowSplash { get; set; } = true;

    /// <summary>自定义启动图（用户数据目录内的相对文件名）；null / 空表示用内置图。</summary>
    public string? SplashImage { get; set; }

    /// <summary>是否显示目录面板。</summary>
    public bool ShowOutline { get; set; } = true;

    /// <summary>是否显示诊断面板。</summary>
    public bool ShowProblems { get; set; }

    /// <summary>诊断面板过滤档位：<c>All</c> / <c>Error</c> / <c>Warning</c> / <c>Info</c>。</summary>
    public string ProblemFilter { get; set; } = "All";

    /// <summary>教程结业测试的历史最好成绩（百分制）；-1 表示还没考过。</summary>
    public int TutorialBestScore { get; set; } = -1;

    /// <summary>已完成练习的课序号（0 起）。</summary>
    public List<int> TutorialPracticeDone { get; set; } = [];

    /// <summary>最近打开文档的路径列表（最新在前，最多 <see cref="MaxRecentFiles"/> 条）。</summary>
    public List<string> RecentFiles { get; set; } = [];

    /// <summary>最近打开列表上限。</summary>
    public const int MaxRecentFiles = 8;

    /// <summary>把一条路径移到最近列表首位；空值忽略，重复路径去重，超出上限截断。</summary>
    public void RememberRecentFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var value = path.Trim();
        RecentFiles.RemoveAll(p => string.Equals(p, value, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, value);
        if (RecentFiles.Count > MaxRecentFiles)
        {
            RecentFiles.RemoveRange(MaxRecentFiles, RecentFiles.Count - MaxRecentFiles);
        }
    }

    /// <summary>是否启用中文文本格式检查（中英文间空格、中英文标点混用等）。
    /// 默认关闭，仅在开启后才会在诊断面板中展示中文格式问题。</summary>
    public bool EnableChineseFormatCheck { get; set; }

    /// <summary>是否自动纠正可自动纠错的中文格式问题（在写回源码时应用）。
    /// 默认关闭：仅在诊断面板提示，不改动源码。</summary>
    public bool AutoCorrectChineseFormat { get; set; }

    /// <summary>是否允许打开超大文件（超过 <see cref="LargeFileThresholdBytes"/> 字节时受此开关控制）。
    /// 默认关闭：未启用时，大于阈值的文件拒绝打开，避免一次性把超大文本塞进编辑器卡死 UI。</summary>
    public bool EnableLargeFileSupport { get; set; }

    /// <summary>超大文件阈值：1.75 MB（1_835_008 字节）。大于此值且未启用 <see cref="EnableLargeFileSupport"/> 时拒绝打开。</summary>
    public const long LargeFileThresholdBytes = 1L * 1024 * 1024 * 7 / 4; // 1.75 MB

    /// <summary>是否启用安全保护（文件读写、剪贴板、打印等敏感行为的申报→裁决→执行→审计）。
    /// 默认 <c>true</c>：所有敏感行为都经安全运行时（SRT）申报与审计。
    /// 设为 <c>false</c> 后，程序不再拦截敏感行为，相当于关闭保护墙——仅供用户在设置里主动关闭。</summary>
    public bool EnableSafetyProtection { get; set; } = true;

    public const string PreviewThemeFollow = "follow";
    public const string ViewModeEditor = "editor";
    public const string ViewModeSplit = "split";
    public const string ViewModePreview = "preview";

    /// <summary>复制一份（用于「打开设置前快照 → 取消时回滚」）。</summary>
    public AppSettings Clone() => new()
    {
        InterfaceDark = InterfaceDark,
        PreviewTheme = PreviewTheme,
        Zoom = Zoom,
        WordWrap = WordWrap,
        StrictMode = StrictMode,
        DefaultViewMode = DefaultViewMode,
        Language = Language,
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight,
        WindowMaximized = WindowMaximized,
        LastDirectory = LastDirectory,
        ShowSplash = ShowSplash,
        SplashImage = SplashImage,
        ShowOutline = ShowOutline,
        ShowProblems = ShowProblems,
        ProblemFilter = ProblemFilter,
        TutorialBestScore = TutorialBestScore,
        TutorialPracticeDone = [.. TutorialPracticeDone],
        RecentFiles = [.. RecentFiles],
        EnableLargeFileSupport = EnableLargeFileSupport,
        EnableChineseFormatCheck = EnableChineseFormatCheck,
        AutoCorrectChineseFormat = AutoCorrectChineseFormat,
        EnableSafetyProtection = EnableSafetyProtection,
    };

    /// <summary>
    /// 恢复界面偏好默认值；保留最近打开列表与教程成绩 / 练习进度，避免「恢复默认」顺手清掉用户积累。
    /// </summary>
    public void ResetPreferences()
    {
        InterfaceDark = false;
        PreviewTheme = PreviewThemeFollow;
        Zoom = 1d;
        WordWrap = true;
        StrictMode = false;
        DefaultViewMode = ViewModeSplit;
        Language = Localizer.SystemDefault;
        WindowWidth = 0d;
        WindowHeight = 0d;
        WindowMaximized = false;
        LastDirectory = null;
        ShowSplash = true;
        SplashImage = null;
        ShowOutline = true;
        ShowProblems = false;
        ProblemFilter = "All";
        EnableLargeFileSupport = false;
        EnableChineseFormatCheck = false;
        AutoCorrectChineseFormat = false;
        EnableSafetyProtection = true;
    }

    /// <summary>把越界的取值拉回合法范围；任何非法字符串都回退默认值。</summary>
    public void Normalize()
    {
        PreviewTheme = PreviewTheme is "default" or "dark" or "print" or "accessible" or PreviewThemeFollow
            ? PreviewTheme
            : PreviewThemeFollow;

        DefaultViewMode = DefaultViewMode is ViewModeEditor or ViewModePreview or ViewModeSplit
            ? DefaultViewMode
            : ViewModeSplit;

        Language = Language is Localizer.Chinese or Localizer.English or Localizer.SystemDefault
            ? Language
            : Localizer.SystemDefault;

        ProblemFilter = ProblemFilter is "All" or "Error" or "Warning" or "Info"
            ? ProblemFilter
            : "All";

        Zoom = Math.Clamp(double.IsFinite(Zoom) ? Zoom : 1d, 0.5d, 2d);
        WindowWidth = NormalizeWindowExtent(WindowWidth, MinWindowWidth);
        WindowHeight = NormalizeWindowExtent(WindowHeight, MinWindowHeight);
        LastDirectory = string.IsNullOrWhiteSpace(LastDirectory) ? null : LastDirectory.Trim();

        // 布尔型开关不存在越界，Normalize 仅保留以保持结构与未来扩展。
        if (string.IsNullOrWhiteSpace(SplashImage))
        {
            SplashImage = null;
        }

        // 教程进度：成绩越界一律视为「还没考」，课序号只保留合法范围。
        if (TutorialBestScore is < -1 or > 100)
        {
            TutorialBestScore = -1;
        }

        TutorialPracticeDone = TutorialPracticeDone is null
            ? []
            : [.. TutorialPracticeDone.Where(i => i >= 0).Distinct().Order()];

        RecentFiles = RecentFiles is null
            ? []
            : [.. RecentFiles
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxRecentFiles)];
    }

    private static double NormalizeWindowExtent(double value, double minimum)
        => double.IsFinite(value) && value > 0d
            ? Math.Clamp(Math.Round(value), minimum, MaxWindowExtent)
            : 0d;
}
