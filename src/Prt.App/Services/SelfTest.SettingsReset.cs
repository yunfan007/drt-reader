using Prt.App.Services;

namespace Prt.App.Services;

// 设置：恢复默认偏好（保留用户积累的最近打开列表与教程进度）自检。
internal static partial class SelfTest
{
    private static string SettingsResetCase()
    {
        var settings = new AppSettings
        {
            InterfaceDark = true,
            PreviewTheme = "dark",
            Zoom = 1.8,
            WordWrap = false,
            StrictMode = true,
            DefaultViewMode = AppSettings.ViewModeEditor,
            Language = Localizer.English,
            WindowWidth = 1500,
            WindowHeight = 920,
            WindowMaximized = true,
            LastDirectory = @"C:\docs",
            ShowSplash = false,
            SplashImage = "splash.png",
            ShowOutline = false,
            ShowProblems = true,
            ProblemFilter = "Error",
            TutorialBestScore = 88,
            TutorialPracticeDone = [0, 2],
            RecentFiles = ["recent-a.prt", "recent-b.prt"],
            EnableLargeFileSupport = true,
            EnableChineseFormatCheck = true,
            AutoCorrectChineseFormat = true,
            EnableSafetyProtection = false,
        };

        settings.ResetPreferences();
        if (settings.InterfaceDark
            || settings.PreviewTheme != AppSettings.PreviewThemeFollow
            || Math.Abs(settings.Zoom - 1d) > 0.0001
            || !settings.WordWrap
            || settings.StrictMode
            || settings.DefaultViewMode != AppSettings.ViewModeSplit
            || settings.Language != Localizer.SystemDefault
            || settings.WindowWidth != 0d
            || settings.WindowHeight != 0d
            || settings.WindowMaximized
            || settings.LastDirectory is not null
            || !settings.ShowSplash
            || settings.SplashImage is not null
            || !settings.ShowOutline
            || settings.ShowProblems
            || settings.ProblemFilter != "All"
            || settings.EnableLargeFileSupport
            || settings.EnableChineseFormatCheck
            || settings.AutoCorrectChineseFormat
            || !settings.EnableSafetyProtection)
        {
            throw new InvalidOperationException("恢复默认设置后仍有偏好项未回到默认值");
        }

        if (settings.TutorialBestScore != 88
            || settings.TutorialPracticeDone.Count != 2
            || settings.RecentFiles.Count != 2
            || settings.RecentFiles[0] != "recent-a.prt")
        {
            throw new InvalidOperationException("恢复默认设置误清了最近打开或教程进度");
        }

        var clamped = new AppSettings { WindowWidth = 200, WindowHeight = double.NaN, LastDirectory = "  " };
        clamped.Normalize();
        if (clamped.WindowWidth != AppSettings.MinWindowWidth
            || clamped.WindowHeight != 0d
            || clamped.LastDirectory is not null)
        {
            throw new InvalidOperationException(
                $"窗口尺寸或目录记忆收敛异常：宽 {clamped.WindowWidth}，高 {clamped.WindowHeight}");
        }

        return "偏好项全部回到默认值；最近打开列表、教程成绩与练习进度保持不动；窗口尺寸越界与非法值收敛正常";
    }
}