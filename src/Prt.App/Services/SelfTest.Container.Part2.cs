using System.Windows;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：**容器与文档级**（P4；<see cref="SelfTest"/> 的 partial）。
/// <para>覆盖 §4.5（块选区包裹、容器属性、章节层级）与 §4.6 / §4.7 的降级说明与参数面板。</para>
/// </summary>
internal static partial class SelfTest
{
    private static async Task<string> SectionLevelAsync()
    {
        const string text =
            "::: section id=\"s1\" title=\"第一章\"\n一章内容。\n::: end section\n\n"
            + "::: section id=\"s2\" title=\"第二章\"\n二章内容。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            var sections = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SectionBlock>().ToList();

            if (!view.DemoteSection(sections[1], out var demoteReason))
            {
                throw new InvalidOperationException("章节降级失败：" + demoteReason);
            }

            await view.ReparseAsync();
            var afterDemote = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var outer = afterDemote.Root.Children.OfType<SectionBlock>().ToList();
            if (afterDemote.HasErrors || outer.Count != 1
                || !outer[0].Children.OfType<SectionBlock>().Any(child => child.Id == "s2"))
            {
                throw new InvalidOperationException("降级后第二章没有成为第一章的下一级：" + Escape(view.Text));
            }

            // 升级：把第二章重新挪出第一章。
            var nested = outer[0].Children.OfType<SectionBlock>().First(child => child.Id == "s2");
            if (!view.PromoteSection(nested, out var promoteReason))
            {
                throw new InvalidOperationException("章节升级失败：" + promoteReason);
            }

            await view.ReparseAsync();
            var afterPromote = view.Document ?? throw new InvalidOperationException("解析结果为空");
            if (afterPromote.HasErrors
                || afterPromote.Root.Children.OfType<SectionBlock>().Count() != 2)
            {
                throw new InvalidOperationException("升级后两章应回到同级：" + Escape(view.Text));
            }

            view.Undo();
            await view.ReparseAsync();
            view.Undo();
            await view.ReparseAsync();
            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("两次撤销应逐字回原：" + Escape(view.Text));
            }

            // 第一章（无上一个同级章节）降级：拒绝并说明。
            var first = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<SectionBlock>().First();
            if (view.DemoteSection(first, out var topReason))
            {
                throw new InvalidOperationException("最前面的章节不该能降级");
            }

            if (!topReason.Contains("最前面", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("首章降级的拒绝原因不明确：" + topReason);
            }

            // 顶层章节升级：拒绝并说明。
            if (view.PromoteSection(first, out var outerReason))
            {
                throw new InvalidOperationException("顶层章节不该能升级");
            }

            if (!outerReason.Contains("最外层", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("顶层章节升级的拒绝原因不明确：" + outerReason);
            }

            return "第二章可降为第一章的下一级、再升回同级（两次撤销回原）；首章降级 / 顶层升级都拒绝并说明";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>§4.6 / §4.7：公式块与计算块的面板带说明文案，参数可写回。</summary>
    private static async Task<string> DegradationNoteAsync()
    {
        // 计算块用 `::: func 名称(形参…)`：它是标准定义的计算区（12.1），首行又是自由文本，
        // 正好覆盖"首行参数走自由文本通道"这条写回路径。
        const string text = "::: equation id=\"eq-1\" caption=\"公式\"\nE = mc^2\n::: end equation\n\n"
                            + "::: func 三倍(x)\nMUL r0, x, 3\nRETURN r0\n::: end func\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            if (view.Document is not { } initial || initial.HasErrors)
            {
                throw new InvalidOperationException("夹具本身无法干净解析：" + Escape(view.Text));
            }
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var equation = document.Root.Children.OfType<EquationBlock>().FirstOrDefault()
                           ?? throw new InvalidOperationException("夹具缺少公式块");
            var computation = document.Root.Children.OfType<ComputationBlock>().FirstOrDefault()
                              ?? throw new InvalidOperationException("夹具缺少计算块");

            if (!view.ShowBlockProperties(equation))
            {
                throw new InvalidOperationException("公式块没有可打开的属性面板");
            }

            var equationNote = view.PropertyPanelNoteForTest;
            if (equationNote is null || !equationNote.Contains("第 13 章", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("公式面板缺少降级说明：" + (equationNote ?? "（无）"));
            }

            view.CloseBlockProperties();

            if (!view.ShowBlockProperties(computation))
            {
                throw new InvalidOperationException("计算块没有可打开的属性面板");
            }

            var computeNote = view.PropertyPanelNoteForTest;
            if (computeNote is null || !computeNote.Contains("PRTA", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("计算块面板缺少说明文案：" + (computeNote ?? "（无）"));
            }

            view.CloseBlockProperties();

            // 计算块的参数（首行冒号后的部分）由面板写回块头行。
            var computationAgain = (view.Document ?? throw new InvalidOperationException("解析结果为空"))
                .Root.Children.OfType<ComputationBlock>().First();
            var fields = BlockPropertyCatalog.Describe(computationAgain, hasTitleParameter: false, hasFreeText: false);
            if (fields.Count == 0)
            {
                throw new InvalidOperationException("计算块应当有可编辑参数（首行参数部分）");
            }

            // 该字段必须落在**自由文本**通道：计算块首行是任意表达式，不能拆成 k="v" 参数，
            // 面板也据此把它交给"整段替换类型名之后的内容"这条写回路径
            //（BlockPropertyWriter.TryReplaceHeaderBody，见 ApplyBlockProperties）。
            if (fields[0].Target != PropertyFieldTarget.FreeText)
            {
                throw new InvalidOperationException("计算块的首行参数字段应当走自由文本通道，实得 " + fields[0].Target);
            }

            if (!view.ApplyBlockPropertiesForTest(
                    computationAgain,
                    Array.Empty<HeaderUpdate>(),
                    "四倍(x)"))
            {
                throw new InvalidOperationException("计算块参数写回失败");
            }

            await view.ReparseAsync();
            if (!view.Text.Contains("四倍(x)", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("计算块参数没写回：" + Escape(view.Text));
            }

            if (view.Document is not { } final || final.HasErrors)
            {
                throw new InvalidOperationException("改参数后无法干净回读：" + Escape(view.Text));
            }

            return "公式 / 计算块面板都带说明文案，计算块首行参数可写回并干净回读";
        }
        finally
        {
            window.Close();
        }
    }
}
