using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Views;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Services;

// 可视化编辑（WYSIWYG）专项用例（SelfTest 的 partial）。
//
// 用例考的是「所见即所得」的四条硬约束：
//   1. 编辑面呈现的是**渲染结果**，不是源码（标记符号不出现在编辑面里）；
//   2. 行内格式随编辑联动（在加粗段内写入的字符，提交后仍在 `**…**` 之内）；
//   3. 原子令牌（键盘按键 / 脚注 / 交叉引用）在改动别处后**原文逐字保留**；
//   4. 写回前必须自检：无法安全表达的内容一律拒绝写回，绝不把内容改写成别的结构。
internal static partial class SelfTest
{
    private static async Task<string> ContainerCollapseAsync()
    {
        const string text = "# 标题\n\n::: collapse title=\"补充说明\" default-open=true\n折叠内的段落。\n::: end collapse\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            var paragraph = layout.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("折叠块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入折叠块内段落的编辑态（可能未默认展开）");
            }

            view.InPlaceEditText = "折叠内已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("折叠内已改。", StringComparison.Ordinal)
                || !view.Text.Contains("default-open=true", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("折叠块内容或块头参数异常：" + view.Text);
            }

            return "折叠块内段落就地编辑成功，`default-open` 参数保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>分栏块：栏内段落可原地编辑（栏结构由嵌套 ColumnBlock 承载）。</summary>
    private static async Task<string> ContainerColumnsAsync()
    {
        const string text = "# 标题\n\n::: columns cols=2\n::: column\n左栏文字。\n::: end column\n::: column\n右栏文字。\n::: end column\n::: end columns\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var layout = FirstBlock<LayoutBlock>(view);
            var column = layout.ColumnItems.FirstOrDefault()
                         ?? throw new InvalidOperationException("分栏块缺少栏");
            var paragraph = column.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("栏内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入栏内段落的编辑态（分栏子块可能未登记锚点）");
            }

            if (!string.Equals(view.InPlaceEditText, "左栏文字。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "左栏已改。";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("左栏已改。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("栏内段落未写回：" + view.Text);
            }

            if (!view.Text.Contains("右栏文字。", StringComparison.Ordinal)
                || !view.Text.Contains("::: end columns", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其它栏或分栏结构被破坏：" + view.Text);
            }

            return "栏内段落就地编辑成功，另一栏与分栏结构保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>章节标题取自 `title="…"` 参数：只替换参数值，`id` 等其余属性不动。</summary>
    private static async Task<string> SectionTitleParameterAsync()
    {
        const string text = "# 标题\n\n::: section id=\"sec-design\" title=\"设计要点\"\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "设计要点", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "设计要点（改）";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("title=\"设计要点（改）\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题参数未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"sec-design\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("其余属性被改动：" + view.Text);
            }

            return "仅 `title` 参数值被替换，`id` 与块体保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>章节标题取自块头自由文本（`::: section 我的标题`）：替换类型名之后的文本。</summary>
    private static async Task<string> SectionTitleFreeTextAsync()
    {
        const string text = "# 标题\n\n::: section 我的标题\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "我的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "改写后的标题";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("::: section 改写后的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("自由文本标题未写回：" + view.Text);
            }

            return "块头自由文本标题写回正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>标题来自块内标题行：预览中定位不到来源，必须拒绝写回、源码不动。</summary>
    private static async Task<string> SectionTitleFallbackRefusedAsync()
    {
        const string text = "# 标题\n\n::: section\n# 章标题\n章内正文。\n::: end section\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var section = FirstBlock<SectionBlock>(view);
            if (!view.BeginInPlaceEdit(section))
            {
                throw new InvalidOperationException("未能进入章节标题的可视化编辑态");
            }

            view.InPlaceEditText = "不该生效的标题";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (view.Text.Contains("不该生效的标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块内标题行来源本应拒绝写回，实际却写入了：" + view.Text);
            }

            if (!view.Text.Contains("# 章标题", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝写回时源码被改动：" + view.Text);
            }

            view.CancelInPlaceEdit();
            return "块内标题行来源被拒绝写回，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 代码块：内容按**逐字**写回——代码里的 `*` 不得被当成行内标记转义，
    /// 围栏与语言标记必须原样保留。
    /// </summary>
    private static async Task<string> VerbatimCodeBlockAsync()
    {
        const string text = "# 标题\n\n```js\nconst a = 1;\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "const a = 1;", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "const b = 2 * 3;\nreturn b * b;";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("const b = 2 * 3;", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码内容未写回：" + view.Text);
            }

            if (view.Text.Contains("\\*", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("代码内容被当成行内标记转义了：" + view.Text);
            }

            if (!view.Text.Contains("```js", StringComparison.Ordinal)
                || !view.Text.Contains("\n```\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏或语言标记被破坏：" + view.Text);
            }

            return "代码原样写回（`*` 未被转义），围栏与 `js` 语言标记保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>公式块：正文写回，块头参数（id / caption）与结束围栏不受影响。</summary>
    private static async Task<string> VerbatimEquationBlockAsync()
    {
        const string text = "# 标题\n\n::: equation id=\"eq1\" caption=\"勾股定理\"\na^2 + b^2 = c^2\n::: end equation\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var equation = FirstBlock<EquationBlock>(view);
            if (!view.BeginInPlaceEdit(equation))
            {
                throw new InvalidOperationException("未能进入公式块的可视化编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "a^2 + b^2 = c^2", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面文本不符：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "a^2 + b^2 = c^2 + 1";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("a^2 + b^2 = c^2 + 1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("公式正文未写回：" + view.Text);
            }

            if (!view.Text.Contains("id=\"eq1\"", StringComparison.Ordinal)
                || !view.Text.Contains("caption=\"勾股定理\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("块头参数被改动：" + view.Text);
            }

            if (!view.Text.Contains("::: end equation", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("结束围栏被破坏：" + view.Text);
            }

            return "公式正文写回，`id` / `caption` 与结束围栏均保留";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>逐字内容里出现围栏行会提前结束该块——必须拒绝写回，源码不动。</summary>
    private static async Task<string> VerbatimFenceConflictRefusedAsync()
    {
        const string text = "# 标题\n\n```js\nconst a = 1;\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            view.InPlaceEditText = "第一行\n```\n第三行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            // §4.6（P4）：正文含围栏行时不再拒绝，而是**换标记**（``` → ~~~）后照常写回。
            if (!view.Text.Contains("第三行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("含围栏行的内容没有被写回：" + view.Text);
            }

            if (!view.Text.Contains("~~~", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("围栏没有换成另一种标记：" + view.Text);
            }

            if (view.Document is not { } document || document.HasErrors
                || document.Root.Children.OfType<CodeBlock>().FirstOrDefault() is not { } reparsed
                || !string.Equals(reparsed.Code.TrimEnd('\n'), "第一行\n```\n第三行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换标记后代码内容没有逐字保留 / 无法干净回读：" + view.Text);
            }

            // 一次撤销 = 一步：回到原来的三反引号围栏。
            view.Undo();
            await view.ReparseAsync();
            if (!view.Text.Contains("```", StringComparison.Ordinal)
                || view.Text.Contains("~~~", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("一次撤销没有回到原来的围栏：" + view.Text);
            }

            return "含围栏行的代码内容改以 `~~~` 围栏写回（内容逐字保留、干净回读、一次撤销回原）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// §4.6（P4）：正文同时占用两种围栏标记（``` 与 ~~~）时无法表达——按 8.2 / 8.7
    /// 围栏按"行首三个同种字符"闭合，换标记也避不开，此时**拒绝并说明**，源码不动。
    /// </summary>
    private static async Task<string> VerbatimFenceConflictUnavoidableAsync()
    {
        const string text = "```\n原内容\n```\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var code = FirstBlock<CodeBlock>(view);
            if (!view.BeginInPlaceEdit(code))
            {
                throw new InvalidOperationException("未能进入代码块的可视化编辑态");
            }

            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            view.InPlaceEditText = "上\n```\n中\n~~~\n下";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("无法避让时本就该拒绝，源码却变了：" + view.Text);
            }

            if (status is null || !status.Contains("无法表达", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝原因没说清为什么表达不了：" + (status ?? "（无）"));
            }

            if (!view.IsInPlaceEditing)
            {
                throw new InvalidOperationException("拒绝写回后编辑态被关闭（应保持以便用户修正）");
            }

            view.CancelInPlaceEdit();
            return "两种围栏标记都被正文占用时拒绝写回并说明原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>取文档中的首个指定类型块。</summary>
    private static T FirstBlock<T>(DocumentView view) where T : PrtBlock
    {
        var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
        return document.Root.Children.OfType<T>().FirstOrDefault()
               ?? throw new InvalidOperationException("测试文档缺少 " + typeof(T).Name);
    }

    /// <summary>
    /// 引用块内**跨多行**的段落：逐行把 `&gt; ` 前缀补回后整段替换（P1 文本层放宽）。
    /// <para>
    /// 旧行为是**拒绝**——理由是"逐行前缀无法自动补回"。放宽的依据是：前缀由块自身的列号给出
    /// （引用子块的列号就是越过 `&gt; ` 之后的位置），逐行补回是确定的，不必猜。
    /// </para>
    /// </summary>
    private static async Task<string> EditSurfaceMultiLineQuoteAsync()
    {
        const string text = "# 标题\n\n> 引用第一行\n> 引用第二行\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var document = view.Document ?? throw new InvalidOperationException("解析结果为空");
            var quote = document.Root.Children.OfType<QuoteBlock>().FirstOrDefault()
                        ?? throw new InvalidOperationException("测试文档缺少引用块");
            var paragraph = quote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                            ?? throw new InvalidOperationException("引用块内缺少段落");

            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入引用块内段落的可视化编辑态");
            }

            // 两行合成一行：目标区间跨两行，写回应把第二行一并吃掉（不再拒绝）。
            view.InPlaceEditText = "整段改写";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 整段改写", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行引用块未写回：" + view.Text);
            }

            if (view.Text.Contains("引用第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("合并成一行后旧的第二行仍在：" + view.Text);
            }

            // 结构未变：仍是一个引用块、一个段落。
            var reparsedQuote = FirstBlock<QuoteBlock>(view);
            var reparsedParagraph = reparsedQuote.Children.OfType<ParagraphBlock>().FirstOrDefault()
                                    ?? throw new InvalidOperationException("写回后引用块内段落丢失");

            // 一行拆两行：每一行都要带 `> ` 前缀；回读应得到刚写下的那一行。
            if (!view.BeginInPlaceEdit(reparsedParagraph))
            {
                throw new InvalidOperationException("未能再次进入引用块内段落的编辑态");
            }

            if (!string.Equals(view.InPlaceEditText, "整段改写", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读引用块内段落不一致：" + view.InPlaceEditText);
            }

            view.InPlaceEditText = "拆成第一行\n拆成第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("> 拆成第一行\n> 拆成第二行", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("跨行写回未逐行补回引用前缀：" + view.Text);
            }

            return "引用块内的多行段落可写回（合并 / 拆分都逐行补回 `> ` 前缀）";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：列表条目里的多行写法必须被挡住（过去只替换第一行，会把续行留成新段落）。</summary>
    private static async Task<string> EditSurfaceListItemMultilineRefusedAsync()
    {
        const string text = "- 第一项\n- 第二项\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var list = FirstBlock<ListBlock>(view);
            var item = list.Items[1];
            if (!view.BeginInPlaceEdit(item))
            {
                throw new InvalidOperationException("未能进入列表条目的编辑态");
            }

            view.InPlaceEditText = "拆成第一行\n拆成第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("被挡住时源码仍被改写：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未给出可读原因，实际提示：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "列表条目的多行写法被挡住并给出原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：条目内已有子块（续行）时，条目正文改写必须被挡住（否则会丢子块或改结构）。</summary>
}
