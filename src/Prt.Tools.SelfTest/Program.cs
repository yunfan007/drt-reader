using System.Text;

namespace Prt.Tools.SelfTest;

/// <summary>
/// 启动自检的交互式驱动端。自检本体在 Prt.App 里（同一条代码路径、同一批用例），
/// 本工具只换"怎么跑"：菜单选组、实时逐条显示、前后两次对比、一键打开报告。
/// <para>
/// 退出码与 Prt.App 的自检一致：0 全通过 / 1 有用例失败 / 2 报告没写出去；
/// 本工具自身的参数或路径错误也用 2（"这次运行不完整"，与"用例失败"区分）。
/// </para>
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var options = Options.Parse(args);
        if (!options.TryResolveApp(out var appPath, out var error))
        {
            Ui.Error(error);
            return 2;
        }

        var host = new SelfTestHost(appPath, options.ResolveReportPath());
        if (options.ListGroups)
        {
            return ListGroups(host);
        }

        if (!options.WantsMenu)
        {
            // --all / --group / --quiet 都是非交互：任何一项给了就直接跑一次。
            // （只判 --all 会让 `--group 审计` 静静地进菜单、等在键盘上，看起来像卡死。）
            return await RunOnceAsync(host, options).ConfigureAwait(false);
        }

        var menu = new Menu(host);
        return await menu.RunAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>非交互跑一次（`--all` / `--group`），与菜单跑的是同一条路径。</summary>
    private static async Task<int> RunOnceAsync(SelfTestHost host, Options options)
    {
        if (!options.Quiet)
        {
            Ui.Info("应用：" + host.AppPath);
            Ui.Info("报告：" + host.ReportPath);
        }

        var code = await host.RunAsync(options.Groups, onCase: item =>
        {
            if (options.Quiet)
            {
                return;
            }

            if (item.Passed)
            {
                Ui.Ok(item.Short());
            }
            else
            {
                Ui.Error(item.Short(200));
            }
        }, CancellationToken.None).ConfigureAwait(false);

        var report = ReportFile.Load(host.ReportPath);
        if (report is not null)
        {
            if (report.FailedCount > 0)
            {
                Ui.Error(report.Summary);
            }
            else
            {
                Ui.Ok(report.Summary);
            }
        }

        return code;
    }

    private static int ListGroups(SelfTestHost host)
    {
        if (!host.TryQueryGroups(out var groups, out var error))
        {
            Ui.Error(error);
            return 2;
        }

        foreach (var group in groups)
        {
            Console.WriteLine(group);
        }

        return 0;
    }
}
