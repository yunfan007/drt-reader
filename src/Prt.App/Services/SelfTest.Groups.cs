using System.IO;
using Perisc.Safety;

namespace Prt.App.Services;

/// <summary>
/// 自检的**用例组清单**与 <c>--selftest</c> 的参数解析。
/// <para>
/// 组名是三处共用的同一份来源：① 每组自检函数开头的 <see cref="CaseRunner.BeginGroup"/>；
/// ② 命令行 <c>--group</c> 过滤；③ <c>--list-groups</c> 写给交互式自检工具的清单。
/// 组名写死成常量而不是运行时从函数名推导——报告与文档里引用的是这些中文名，改名即改口径。
/// </para>
/// <para>
/// 它是 <see cref="SelfTest"/> 的嵌套类型（不是新的顶层类型）：既满足 D-06「一文件一职责」
/// （清单单独成文件），又不引入新的"一文件多类"命中。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>用例组名常量与全集。</summary>
    internal static class GroupNames
    {
        internal const string ParseExport = "解析与导出";
        internal const string Editing = "编辑与选区";
        internal const string Serialization = "序列化";
        internal const string Activation = "激活与设置";
        internal const string Shell = "外壳与打印";
        internal const string EditSurface = "可视化编辑面";
        internal const string SourceEditor = "源码编辑器";
        internal const string Standards = "标准符合性";
        internal const string BlockSelection = "块选区";
        internal const string TableList = "表格与列表";
        internal const string BlockConvert = "块转换";
        internal const string Container = "容器与文档级";
        internal const string Find = "查找与替换";
        internal const string Shortcut = "撤销与快捷键";
        internal const string Problems = "诊断面板";
        internal const string Tutorial = "教程";
        internal const string License = "授权与时钟";
        internal const string Audit = "审计";
        internal const string Compute = "计算（PRTA）";
        internal const string Safety = "安全链路";

        /// <summary>按 RunAsync 的执行顺序排列——清单顺序即报告顺序。</summary>
        internal static readonly string[] All =
        {
            ParseExport, Editing, Serialization, Activation, Shell, EditSurface, SourceEditor, Standards,
            BlockSelection, TableList, BlockConvert, Container, Find, Shortcut, Problems,
            Tutorial, License, Audit, Compute, Safety,
        };
    }

    /// <summary>`--selftest` 之后的参数：报告路径、用例组过滤、清单输出文件。</summary>
    internal readonly record struct CommandLine(string? ReportPath, string[]? Groups, string? ListGroupsFile);

    /// <summary>
    /// 解析 `--selftest [报告路径] [--group 组名,组名] [--list-groups 文件]`。
    /// 不认识的位置参数按报告路径处理（与历史用法 `--selftest 报告.txt` 兼容）。
    /// </summary>
    internal static CommandLine ParseArgs(string[] args)
    {
        string? report = null;
        string? listGroups = null;
        string[]? groups = null;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--group", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                groups = SplitGroups(args[++i]);
            }
            else if (string.Equals(arg, "--list-groups", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                listGroups = args[++i];
            }
            else if (report is null && !arg.StartsWith("--", StringComparison.Ordinal))
            {
                report = arg;
            }
        }

        return new CommandLine(report, groups, listGroups);
    }

    /// <summary>把 `--group` 的取值切成组名数组（逗号 / 分号 / 空白分隔，大小写不敏感）。</summary>
    /// <summary>`--group` 的分隔符（逗号 / 分号 / 空白）。</summary>
    private static readonly char[] GroupSeparators = { ',', ';', ' ' };

    private static string[] SplitGroups(string raw) =>
        raw.Split(GroupSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>把用例组清单写成一个多行文本文件（供交互式自检工具读取）。</summary>
    internal static bool TryWriteGroupList(string path)
    {
        try
        {
            SafeRuntime.File.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!, "创建自检清单目录");
            var result = SafeRuntime.File.WriteText(path, string.Join('\n', GroupNames.All) + "\n", "写入自检用例组清单");
            return result.Executed;
        }
        catch (Exception)
        {
            // 写不出去就没有清单可用：调用方据返回值以退出码 2 表达"清单未产出"，
            // 不再另找落点（本程序的落点只有命令行给的那一处）。
            return false;
        }
    }

    /// <summary>组名是否有效（`--group` 打错字时明确报错，而不是静默跑零个用例）。</summary>
    internal static bool IsKnownGroup(string name) =>
        Array.Exists(GroupNames.All, g => string.Equals(g, name, StringComparison.Ordinal));
}
