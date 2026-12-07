using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Prt.Tools.SelfTest;

/// <summary>
/// 自检的**进程宿主**：用 `dotnet exec Prt.App.dll --selftest …` 跑真身，
/// 边跑边把报告里新增的用例行读出来（Prt.App 每跑完一条就把该行追加进报告），
/// 于是"实时进度"不需要任何额外的进度协议——报告本身就是进度流。
/// </summary>
internal sealed class SelfTestHost
{
    private const int PollMilliseconds = 120;

    private int _emitted;

    public SelfTestHost(string appPath, string reportPath, string dotnetPath = "dotnet")
    {
        AppPath = Path.GetFullPath(appPath);
        ReportPath = Path.GetFullPath(reportPath);
        DotnetPath = dotnetPath;
        DotnetPath = dotnetPath;
    }

    /// <summary>Prt.App.dll 的完整路径。</summary>
    public string AppPath { get; }

    /// <summary>dotnet 宿主（默认取 PATH 上的 dotnet）。</summary>
    public string DotnetPath { get; }

    /// <summary>报告文件的完整路径。</summary>
    public string ReportPath { get; }

    /// <summary>上一次报告（每次跑之前把上一份挪到这里，供对比）。</summary>
    public string PreviousReportPath => ReportPath + ".prev";

    /// <summary>跑自检；返回 Prt.App 的退出码（0 全通过 / 1 有用例失败 / 2 报告写不出去）。</summary>
    public async Task<int> RunAsync(string[]? groups, Action<CaseLine> onCase, CancellationToken token)
    {
        RotatePreviousReport();
        var startInfo = BuildStartInfo(groups);
        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException("无法启动 dotnet 进程：请确认 dotnet 在 PATH 上。");

        _emitted = 0;
        while (!process.HasExited)
        {
            await Task.Delay(PollMilliseconds, token).ConfigureAwait(false);
            Pump(onCase);
        }

        Pump(onCase);
        return process.ExitCode;
    }

    /// <summary>向 Prt.App 要一份用例组清单（只有它能定义组名，本工具不复制那份名单）。</summary>
    public bool TryQueryGroups(out string[] groups, out string error)
    {
        var groupListPath = Path.Combine(Path.GetTempPath(), "prt-selftest-groups-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var startInfo = new ProcessStartInfo(DotnetPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("exec");
            startInfo.ArgumentList.Add(AppPath);
            startInfo.ArgumentList.Add("--selftest");
            startInfo.ArgumentList.Add("--list-groups");
            startInfo.ArgumentList.Add(groupListPath);

            using (var process = Process.Start(startInfo))
            {
                process?.WaitForExit();
                if (process is null || process.ExitCode != 0 || !File.Exists(groupListPath))
                {
                    groups = Array.Empty<string>();
                    var code = process is null ? "?" : process.ExitCode.ToString(CultureInfo.InvariantCulture);
                    error = "Prt.App 没有交出用例组清单（退出码 " + code + "）。";
                    return false;
                }
            }

            groups = File.ReadAllLines(groupListPath, Encoding.UTF8)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .ToArray();
            error = string.Empty;
            return groups.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // 清单拿不到就退回"跑全部"：这只影响菜单里能不能按组选，不影响自检本身。
            groups = Array.Empty<string>();
            error = "读取用例组清单失败：" + ex.Message;
            return false;
        }
        finally
        {
            TryDelete(groupListPath);
        }
    }

    private ProcessStartInfo BuildStartInfo(string[]? groups)
    {
        var startInfo = new ProcessStartInfo(DotnetPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(AppPath) ?? Directory.GetCurrentDirectory(),
        };
        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(AppPath);
        startInfo.ArgumentList.Add("--selftest");
        startInfo.ArgumentList.Add(ReportPath);
        if (groups is { Length: > 0 })
        {
            startInfo.ArgumentList.Add("--group");
            startInfo.ArgumentList.Add(string.Join(',', groups));
        }

        return startInfo;
    }

    /// <summary>把上一份报告挪到 `.prev`（有的话），并清掉本次报告，免得进度里混进旧内容。</summary>
    private void RotatePreviousReport()
    {
        if (File.Exists(ReportPath))
        {
            File.Copy(ReportPath, PreviousReportPath, overwrite: true);
            File.Delete(ReportPath);
        }
    }

    private void Pump(Action<CaseLine> onCase)
    {
        var cases = ReportFile.ParseCases(ReportPath);
        for (; _emitted < cases.Count; _emitted++)
        {
            onCase(cases[_emitted]);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 临时清单删不掉不影响任何结论：%groupListPath% 里的一个小文件而已。
        }
    }
}
