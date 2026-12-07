namespace Prt.Tools.SelfTest;

/// <summary>
/// 交互式菜单：跑自检、看报告、比前后两次、开报告。
/// 每个动作都落到 <see cref="SelfTestHost"/> 的同一批方法上——菜单不自己实现一遍自检逻辑，
/// 因此"菜单里跑出来的结论"与 `--all` 跑出来的必然一致。
/// </summary>
internal sealed class Menu
{
    /// <summary>组号 / 组名的分隔符（半角逗号 / 全角逗号 / 空格）。</summary>
    private static readonly char[] Separators = { ',', '，', ' ' };

    private SelfTestHost _host;
    private string[] _groups = Array.Empty<string>();

    public Menu(SelfTestHost host) => _host = host;

    /// <summary>跑菜单循环；返回进程退出码（正常退出为 0）。</summary>
    public async Task<int> RunAsync(CancellationToken token)
    {
        QueryGroups();
        while (true)
        {
            Show();
            var answer = Ui.Prompt("请选择：");
            if (answer is null)
            {
                // 输入流结束（例如被管道喂完）：菜单没有"继续问"的对象，直接退出。
                Ui.Info("输入已结束，退出。");
                return 0;
            }

            var choice = answer.Trim().ToLowerInvariant();
            switch (choice)
            {
                case "1":
                    await RunAsync(null, token).ConfigureAwait(false);
                    break;
                case "2":
                    await RunSelectedGroupsAsync(token).ConfigureAwait(false);
                    break;
                case "3":
                    ShowReport();
                    break;
                case "4":
                    Compare();
                    break;
                case "5":
                    OpenReport();
                    break;
                case "6":
                    ChangePaths();
                    break;
                case "7":
                    ShowGroups();
                    break;
                case "q" or "quit" or "exit" or "0":
                    return 0;
                default:
                    Ui.Warn("没有这个选项。");
                    break;
            }
        }
    }

    private void Show()
    {
        Console.WriteLine();
        Console.WriteLine("  DRT 阅读器 · 启动自检（交互式）");
        Ui.Info("应用　：" + _host.AppPath);
        Ui.Info("报告　：" + _host.ReportPath);
        Console.WriteLine();
        Console.WriteLine("   [1] 跑全部自检（实时逐条显示）");
        Console.WriteLine("   [2] 选用例组跑（可多选）");
        Console.WriteLine("   [3] 查看上次报告（默认只看失败）");
        Console.WriteLine("   [4] 与上一次跑对比（新增失败 / 已修复）");
        Console.WriteLine("   [5] 打开报告文件");
        Console.WriteLine("   [6] 设置应用 / 报告路径");
        Console.WriteLine("   [7] 列出用例组");
        Console.WriteLine("   [q] 退出");
    }

    private void QueryGroups()
    {
        if (_host.TryQueryGroups(out var groups, out var error))
        {
            _groups = groups;
            return;
        }

        _groups = Array.Empty<string>();
        Ui.Warn(error);
    }

    private async Task RunAsync(string[]? groups, CancellationToken token)
    {
        Ui.Title(groups is null ? "跑全部自检" : "跑自检（" + groups.Length + " 个用例组）");
        var failed = 0;
        var passed = 0;
        var started = System.Diagnostics.Stopwatch.StartNew();
        var code = await _host.RunAsync(groups, onCase: item =>
        {
            if (item.Passed)
            {
                passed++;
                Ui.Ok(item.Short());
            }
            else
            {
                failed++;
                Ui.Error(item.Short());
            }
        }, token).ConfigureAwait(false);
        started.Stop();

        Console.WriteLine();
        Ui.Info($"用时 {started.Elapsed.TotalSeconds:F1} 秒；通过 {passed} 项，失败 {failed} 项。");
        ReportFile? report = ReportFile.Load(_host.ReportPath);
        if (report is not null && report.Summary.Length > 0)
        {
            Ui.Info(report.Summary);
        }

        Ui.Ok("退出码 " + code + "：" + Describe(code));
        Ui.Pause();
    }

    private async Task RunSelectedGroupsAsync(CancellationToken token)
    {
        if (_groups.Length == 0)
        {
            Ui.Warn("还没拿到用例组清单，无法按组跑。");
            return;
        }

        ShowGroups();
        var raw = (Ui.Prompt("输入组号（逗号分隔，回车 = 全部）：") ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            await RunAsync(null, token).ConfigureAwait(false);
            return;
        }

        var picked = new List<string>();
        foreach (var piece in raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(piece, out var index) && index >= 1 && index <= _groups.Length)
            {
                picked.Add(_groups[index - 1]);
            }
            else if (Array.Exists(_groups, g => string.Equals(g, piece, StringComparison.Ordinal)))
            {
                picked.Add(piece);
            }
            else
            {
                Ui.Warn("忽略无法识别的选项：" + piece);
            }
        }

        if (picked.Count == 0)
        {
            Ui.Warn("没有选中任何用例组。");
            return;
        }

        await RunAsync(picked.ToArray(), token).ConfigureAwait(false);
    }

    private void ShowReport()
    {
        var report = ReportFile.Load(_host.ReportPath);
        if (report is null)
        {
            Ui.Warn("还没有报告：" + _host.ReportPath);
            return;
        }

        var onlyFailed = !string.Equals((Ui.Prompt("只看失败？(Y/n)：") ?? string.Empty).Trim(), "n", StringComparison.OrdinalIgnoreCase);
        Ui.Title("上次报告" + (onlyFailed ? "（只看失败）" : ""));
        var shown = 0;
        foreach (var item in report.Cases)
        {
            if (onlyFailed && item.Passed)
            {
                continue;
            }

            shown++;
            if (item.Passed)
            {
                Ui.Ok(item.Short());
            }
            else
            {
                Ui.Error(item.Short(200));
            }
        }

        if (shown == 0)
        {
            Ui.Ok(onlyFailed ? "没有失败项。" : "报告是空的。");
        }

        Ui.Info(report.Summary);
        Ui.Pause();
    }

    private void Compare()
    {
        var previous = ReportFile.Load(_host.PreviousReportPath);
        var current = ReportFile.Load(_host.ReportPath);
        if (previous is null || current is null)
        {
            Ui.Warn("需要两份报告才能对比：先跑一次、改动代码后再跑一次。");
            return;
        }

        Ui.Title("与上一次跑对比");
        var before = previous.Cases.Where(c => !c.Passed).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var after = current.Cases.Where(c => !c.Passed).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var name in after.Except(before, StringComparer.Ordinal))
        {
            Ui.Error("新增失败：" + name);
        }

        foreach (var name in before.Except(after, StringComparer.Ordinal))
        {
            Ui.Ok("已修复：" + name);
        }

        Ui.Info($"上次数：{previous.Cases.Count} 项 / 失败 {previous.FailedCount} 项；" +
                $"本次：{current.Cases.Count} 项 / 失败 {current.FailedCount} 项");
        if (after.SetEquals(before))
        {
            Ui.Ok("失败集合没有变化。");
        }

        Ui.Pause();
    }

    private void OpenReport()
    {
        if (!File.Exists(_host.ReportPath))
        {
            Ui.Warn("还没有报告文件。");
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_host.ReportPath)
            {
                UseShellExecute = true,
            });
            Ui.Ok("已用系统默认程序打开报告。");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 打不开就没有更下游的处置方：把失败原因说出来，报告路径上方已经打印过。
            Ui.Warn("打开失败：" + ex.Message);
        }
    }

    private void ShowGroups()
    {
        if (_groups.Length == 0)
        {
            Ui.Warn("用例组清单为空（Prt.App 没交出来）。");
            return;
        }

        Ui.Title("用例组");
        for (var i = 0; i < _groups.Length; i++)
        {
            Console.WriteLine($"   [{i + 1,2}] {_groups[i]}");
        }
    }

    private void ChangePaths()
    {
        var app = (Ui.Prompt("Prt.App.dll 路径（回车不变）：") ?? string.Empty).Trim();
        var report = (Ui.Prompt("报告路径（回车不变）：") ?? string.Empty).Trim();
        var nextApp = app.Length > 0 ? app : _host.AppPath;
        var nextReport = report.Length > 0 ? report : _host.ReportPath;
        _host = new SelfTestHost(nextApp, nextReport);
        Ui.Ok("已更新。");
        QueryGroups();
    }

    private static string Describe(int code) => code switch
    {
        0 => "全部通过",
        1 => "有用例失败",
        2 => "报告没写出去（本次运行不完整）",
        _ => "异常退出码",
    };
}
