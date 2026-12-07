namespace Prt.Tools.SelfTest;

/// <summary>
/// 命令行选项与"应用在哪、报告写哪"的解析。
/// 位置查找刻意按「显式给 → 环境变量 → 仓库内约定路径」三级：显式优先，
/// 找不到时**说清试过哪些位置**，而不是报一句"找不到文件"。
/// </summary>
internal sealed record Options
{
    private static readonly string[] BuildConfigurations = { "Release", "Debug" };

    /// <summary>`--group` 的分隔符（半角逗号 / 全角逗号 / 分号 / 空格）。</summary>
    private static readonly char[] GroupSeparators = { ',', '，', ';', ' ' };

    /// <summary>找仓库根时用的起点。</summary>
    private static readonly string[] RootProbeStarts = { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };

    /// <summary>跑全部用例（非交互）。</summary>
    public bool All { get; private init; }

    /// <summary>只列用例组（非交互）。</summary>
    public bool ListGroups { get; private init; }

    /// <summary>少说废话（非交互跑时用）。</summary>
    public bool Quiet { get; private init; }

    /// <summary>Prt.App.dll 的显式位置。</summary>
    public string? AppPath { get; private init; }

    /// <summary>报告文件的显式位置。</summary>
    public string? ReportPath { get; private init; }

    /// <summary>只跑这些用例组（null = 全跑）。</summary>
    public string[]? Groups { get; private init; }

    /// <summary>
    /// 是否进交互菜单：只有**一个非交互开关都没给**才进。
    /// `--group` 也算非交互（否则"只跑一个组"会静静地等在键盘输入上，看起来像卡死）。
    /// </summary>
    public bool WantsMenu => !All && !ListGroups && Groups is null && !Quiet;

    /// <summary>解析 `[--all] [--list-groups] [--group A,B] [--report 路径] [--app 路径] [--quiet]`。</summary>
    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--all":
                    options = options with { All = true };
                    break;
                case "--list-groups":
                    options = options with { ListGroups = true };
                    break;
                case "--quiet":
                    options = options with { Quiet = true };
                    break;
                case "--group" when i + 1 < args.Length:
                    options = options with { Groups = SplitGroups(args[++i]) };
                    break;
                case "--report" when i + 1 < args.Length:
                    options = options with { ReportPath = args[++i] };
                    break;
                case "--app" when i + 1 < args.Length:
                    options = options with { AppPath = args[++i] };
                    break;
                default:
                    break;
            }
        }

        return options;
    }

    /// <summary>报告落点：显式给的优先，否则仓库内 `publish\selftest-report.txt`。</summary>
    public string ResolveReportPath() =>
        Path.GetFullPath(ReportPath ?? Path.Combine(FindRepoRoot() ?? Directory.GetCurrentDirectory(),
            "publish", "selftest-report.txt"));

    /// <summary>
    /// 找 Prt.App.dll：`--app` → 环境变量 `PRT_APP_DLL` → 仓库内 `src\Prt.App\bin\&lt;配置&gt;\net8.0-windows`。
    /// 多个候选同时存在时取**最近修改**的那个（刚构建过的那份）。
    /// </summary>
    public bool TryResolveApp(out string path, out string error)
    {
        var tried = new List<string>();
        foreach (var candidate in EnumerateAppCandidates(tried))
        {
            if (File.Exists(candidate))
            {
                path = candidate;
                error = string.Empty;
                return true;
            }
        }

        path = string.Empty;
        error = "找不到 Prt.App.dll。试过：" + Environment.NewLine + "    " +
                string.Join(Environment.NewLine + "    ", tried) + Environment.NewLine +
                "  先构建（build.ps1 -Task build），或用 --app 指定，或设环境变量 PRT_APP_DLL。";
        return false;
    }

    private IEnumerable<string> EnumerateAppCandidates(List<string> tried)
    {
        if (!string.IsNullOrWhiteSpace(AppPath))
        {
            tried.Add(AppPath);
            yield return Path.GetFullPath(AppPath);
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("PRT_APP_DLL");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            tried.Add(fromEnvironment);
            yield return Path.GetFullPath(fromEnvironment);
        }

        var root = FindRepoRoot();
        if (root is null)
        {
            yield break;
        }

        var found = new List<string>();
        foreach (var configuration in BuildConfigurations)
        {
            var candidate = Path.Combine(root, "src", "Prt.App", "bin", configuration, "net8.0-windows", "Prt.App.dll");
            tried.Add(candidate);
            if (File.Exists(candidate))
            {
                found.Add(candidate);
            }
        }

        foreach (var candidate in found.OrderByDescending(c => File.GetLastWriteTimeUtc(c)))
        {
            yield return candidate;
        }
    }

    /// <summary>从当前目录与程序目录逐级向上找 `DRT.sln`。</summary>
    private static string? FindRepoRoot()
    {
        foreach (var start in RootProbeStarts)
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "DRT.sln")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static string[] SplitGroups(string raw) =>
        raw.Split(GroupSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
