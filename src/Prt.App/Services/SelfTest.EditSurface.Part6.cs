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
    private static async Task<string> TableCellLineStartLiteralAsync()
    {
        const string text = "| 甲 | 乙 |\n| --- | --- |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 0))
            {
                throw new InvalidOperationException("未能进入管道表单元格编辑态");
            }

            view.InPlaceEditText = "- 1";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("| - 1 | 2 |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("单元格未写回字面行首标记：" + view.Text);
            }

            if (!view.Text.Contains("| --- | --- |", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("分隔行被破坏：" + view.Text);
            }

            var reparsed = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(reparsed, 1, 0)
                || !string.Equals(view.InPlaceEditText, "- 1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("回读单元格内容不一致：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "单元格里的 `- ` 按普通文字写回，分隔行与回读内容均正确";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：单元格里的换行必须被拒绝（否则会把表格行拆成两个块），源码一字不动。</summary>
    private static async Task<string> TableCellNewlineRefusedAsync()
    {
        const string text = "| 甲 | 乙 |\n| --- | --- |\n| 1 | 2 |\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var before = view.Text;
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var table = FirstBlock<PipeTableBlock>(view);
            if (!view.BeginCellEditAt(table, 1, 0))
            {
                throw new InvalidOperationException("未能进入管道表单元格编辑态");
            }

            view.InPlaceEditText = "1\n2";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时源码被改动：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时未给出可读原因，实际提示：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "单元格内换行被拒绝并给出原因，源码逐字未变";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：令牌载荷的拆分与重建——可编辑种类必须"拆得出、建得回"，非法值必须拒绝，
    /// 插值 / 日期字面量按标准逐字保留、不可改。
    /// </summary>
    private static string TokenPayloadRoundTrip()
    {
        (EditTokenKind Kind, string Markup)[] roundTrip =
        [
            (EditTokenKind.Kbd, "[[kbd:Ctrl+S]]"),
            (EditTokenKind.Footnote, "^[见附录]"),
            (EditTokenKind.Reference, "[[ref:fig-1|图 1]]"),
            (EditTokenKind.TermLink, "{幂等性|幂等}"),
            (EditTokenKind.Image, "![分层图](img/a.png)"),
            (EditTokenKind.Contents, "[[contents depth=2 mode=numbered]]"),
        ];

        foreach (var (kind, markup) in roundTrip)
        {
            if (!EditTokenPayloads.TryDescribe(kind, markup, out var fields, out var describeReason))
            {
                throw new InvalidOperationException($"拆不出 {kind} 的载荷：{describeReason}");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                values[field.Name] = field.Value;
            }

            if (!EditTokenPayloads.TryBuild(kind, values, null, out var rebuilt, out _, out var buildReason))
            {
                throw new InvalidOperationException($"建不回 {kind} 的标记：{buildReason}");
            }

            if (!string.Equals(rebuilt, markup, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{kind} 往返不一致：『{markup}』→『{rebuilt}』");
            }
        }

        // 非法值：分隔符 / 换行会破坏令牌语法（也会破坏块结构），必须拒绝。
        (EditTokenKind Kind, string Field, string Value, string Why)[] invalid =
        [
            (EditTokenKind.Kbd, "kbd.keys", "Ctrl]]X", "闭括号"),
            (EditTokenKind.Footnote, "footnote.content", "注文]", "闭方括号"),
            (EditTokenKind.Reference, "ref.target", "fig 1", "空格"),
            (EditTokenKind.Image, "image.url", "a(1).png", "圆括号"),
            (EditTokenKind.TermLink, "term.key", "键}", "闭花括号"),
            (EditTokenKind.Contents, "contents.depth", "0", "非正层级"),
        ];

        foreach (var (kind, field, value, why) in invalid)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = value };
            if (EditTokenPayloads.TryBuild(kind, values, null, out var markup, out _, out var reason))
            {
                throw new InvalidOperationException($"{kind} 的非法值（{why}）应被拒绝，实际得到『{markup}』");
            }

            if (reason.Length == 0)
            {
                throw new InvalidOperationException($"{kind} 的非法值被拒时未给出原因");
            }
        }

        // 插值降级与日期字面量的载荷就是源码原文：不可改。
        if (EditTokenPayloads.IsEditable(EditTokenKind.Interpolation)
            || EditTokenPayloads.IsEditable(EditTokenKind.DateLiteral))
        {
            throw new InvalidOperationException("插值 / 日期字面量按标准逐字保留，不应可改载荷");
        }

        return $"{roundTrip.Length} 种令牌载荷往返一致；{invalid.Length} 类非法值均被拒绝并给出原因";
    }

    /// <summary>P1：改 kbd 载荷 → 提交 → 源码里是新的按键标记。</summary>
    private static async Task<string> TokenPayloadKbdAsync()
    {
        const string text = "按 [[kbd:Ctrl+S]] 保存。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            var tokens = view.EditSurfaceTokensForTest;
            if (tokens.Count != 1 || tokens[0].Kind != EditTokenKind.Kbd)
            {
                throw new InvalidOperationException("编辑面里的令牌不符：" + tokens.Count + " 个");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["kbd.keys"] = "Ctrl+Shift+S" };
            if (!view.ApplyTokenPayloadForTest(0, values, out var reason))
            {
                throw new InvalidOperationException("改 kbd 载荷失败：" + reason);
            }

            var afterEdit = view.EditSurfaceTokensForTest;
            if (afterEdit.Count != 1 || !string.Equals(afterEdit[0].Markup, "[[kbd:Ctrl+Shift+S]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("编辑面里的令牌载荷没换：" + afterEdit[0].Markup);
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("按 [[kbd:Ctrl+Shift+S]] 保存。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("改后的载荷没写回源码：" + view.Text);
            }

            return "kbd 载荷「Ctrl+S → Ctrl+Shift+S」就地生效并写回源码";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>P1：引用 / 脚注 / 插图的载荷都能改；非法值被拒且编辑面里的载荷不动。</summary>
    private static async Task<string> TokenPayloadKindsAsync()
    {
        const string text = "引见 [[ref:fig-1|图 1]]、脚注^[原说明]、插图 ![分层图](img/a.png)、按键 [[kbd:Esc]]。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (view.EditSurfaceTokensForTest.Count != 4)
            {
                throw new InvalidOperationException("夹具应有 4 个令牌，实际 " + view.EditSurfaceTokensForTest.Count);
            }

            ApplyToken(view, 0, "ref.target", "tbl-2", "引用目标");
            if (!string.Equals(view.EditSurfaceTokensForTest[0].Markup, "[[ref:tbl-2|图 1]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("引用载荷没换：" + view.EditSurfaceTokensForTest[0].Markup);
            }

            ApplyToken(view, 1, "footnote.content", "改后的说明", "脚注内容");
            if (!string.Equals(view.EditSurfaceTokensForTest[1].Markup, "^[改后的说明]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("脚注载荷没换：" + view.EditSurfaceTokensForTest[1].Markup);
            }

            ApplyToken(view, 2, "image.url", "img/b.png", "插图路径");
            if (!string.Equals(view.EditSurfaceTokensForTest[2].Markup, "![分层图](img/b.png)", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("插图载荷没换：" + view.EditSurfaceTokensForTest[2].Markup);
            }

            // 非法值：键名里出现 `]]` 会破坏令牌语法 → 拒绝，且编辑面里的载荷保持原样。
            var bad = new Dictionary<string, string>(StringComparer.Ordinal) { ["kbd.keys"] = "Esc]]X" };
            if (view.ApplyTokenPayloadForTest(3, bad, out var badReason))
            {
                throw new InvalidOperationException("非法 kbd 载荷本应被拒绝");
            }

            if (badReason.Length == 0
                || !string.Equals(view.EditSurfaceTokensForTest[3].Markup, "[[kbd:Esc]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝非法载荷时编辑面被改动：" + view.EditSurfaceTokensForTest[3].Markup);
            }

            view.CancelInPlaceEdit();
            return "引用 / 脚注 / 插图的载荷均可改；非法 kbd 载荷被拒且编辑面未动";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：拖动换顺序与整体删除都会随提交写回源码。
    /// <para>
    /// 夹具把两个令牌**紧邻**放置：移动元素时它两侧的文字不会跟着走（与文本编辑一致），
    /// 若中间夹着文字，移走之后那段文字会靠拢——那是真实语义，不是缺陷，故不写进期望值。
    /// </para>
    /// </summary>
    private static async Task<string> TokenChipReorderAndDeleteAsync()
    {
        const string text = "按键 [[kbd:A]][[kbd:B]] 结束。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            if (!view.MoveTokenForTest(0, 1))
            {
                throw new InvalidOperationException("拖动换顺序失败");
            }

            var moved = view.EditSurfaceTokensForTest;
            if (moved.Count != 2
                || !string.Equals(moved[0].Markup, "[[kbd:B]]", StringComparison.Ordinal)
                || !string.Equals(moved[1].Markup, "[[kbd:A]]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换顺序后编辑面顺序不符：" + moved[0].Markup + " / " + moved[1].Markup);
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("按键 [[kbd:B]][[kbd:A]] 结束。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("换顺序没写回源码：" + view.Text);
            }

            // 再进去整体删除第一个令牌（等价于选中后按 Delete）。
            var reparsed = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(reparsed))
            {
                throw new InvalidOperationException("未能再次进入可视化编辑态");
            }

            if (!view.DeleteTokenForTest(0))
            {
                throw new InvalidOperationException("整体删除令牌失败");
            }

            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (view.Text.Contains("[[kbd:B]]", StringComparison.Ordinal)
                || !view.Text.Contains("按键 [[kbd:A]] 结束。", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("整体删除没写回源码：" + view.Text);
            }

            return "令牌可拖动换顺序、可整体删除，两者都写回源码";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>自检辅助：改一个令牌的单个字段（等价于在面板里改完点确定）。</summary>
    private static void ApplyToken(DocumentView view, int index, string field, string value, string label)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = value };
        if (!view.ApplyTokenPayloadForTest(index, values, out var reason))
        {
            throw new InvalidOperationException($"改{label}失败：" + reason);
        }
    }

    /// <summary>
    /// P1：行首标记无法转义时**降级**为行内代码保住字面写法（附说明），文字与块身份都不变；
    /// 反引号开头的行无法这样降级，照旧拒绝。
    /// </summary>
    private static string MarkupWriterSoftenLineStart()
    {
        (string Text, string ExpectedPrefix)[] cases =
        [
            ("// 这不是注释", "`//`"),
            ("- 破折号开头", "`-`"),
            ("> 引用模样", "`>`"),
            ("1. 有序模样", "`1.`"),
        ];

        foreach (var (text, prefix) in cases)
        {
            var result = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText(text) }, MarkupTarget.BlockLines);
            if (!result.Success)
            {
                throw new InvalidOperationException($"『{text}』应降级写回，实际被拒：" + result.FailureReason);
            }

            if (!result.Markup.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"『{text}』的降级写法不符：『{result.Markup}』");
            }

            if (result.Note.Length == 0)
            {
                throw new InvalidOperationException($"『{text}』降级后未给出说明");
            }

            var visible = string.Concat(EditInlineProjector.ProjectFromMarkup(result.Markup)
                .Select(run => run.Kind == EditInlineKind.Token ? run.Token?.Markup ?? string.Empty : run.Text));
            if (!string.Equals(visible, text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"降级后文字被改动：『{visible}』≠『{text}』");
            }
        }

        // 只走行内解析的落点：那里行首标记本来就不是结构，不该走降级通道（也就没有说明）。
        var inline = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("- 单元格") }, MarkupTarget.InlineOnly);
        if (!inline.Success || inline.Note.Length != 0)
        {
            throw new InvalidOperationException("只走行内解析的落点不该走降级通道");
        }

        // 反引号族（口径 B）：降级也不可行，拒绝原因必须**具体**（点名反引号 + 指出标准依据 + 给出出口）。
        var backtick = InlineMarkupWriter.TryWrite(new[] { EditInline.NewText("正文 `代码` 片段") }, MarkupTarget.BlockLines);
        if (backtick.Success)
        {
            throw new InvalidOperationException("成对反引号本应拒绝写回，实际却写回了：" + backtick.Markup);
        }

        if (!backtick.FailureReason.Contains("反引号", StringComparison.Ordinal)
            || !backtick.FailureReason.Contains("保留符号", StringComparison.Ordinal)
            || !backtick.FailureReason.Contains("编辑此块源码", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("反引号族的拒绝原因不够具体：" + backtick.FailureReason);
        }

        return $"{cases.Length} 类行首标记降级为行内代码（文字不变、附说明）；行内落点不走降级；反引号族按口径 B 拒绝并给出具体原因";
    }

    /// <summary>P1：段落正文以 `- ` 开头时，提交走降级通道并在提示里说明。</summary>
    private static async Task<string> SoftenLineStartCommitAsync()
    {
        const string text = "普通段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var paragraph = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(paragraph))
            {
                throw new InvalidOperationException("未能进入可视化编辑态");
            }

            view.InPlaceEditText = "- 甲";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("`-` 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未按降级写法写回：" + view.Text);
            }

            if (status is null || !status.Contains("行内代码", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("降级时未给出提示：" + (status ?? "（无）"));
            }

            // 回读：文字仍是「- 甲」（只是那个字符带了代码样式）。
            var reparsed = FirstParagraph(view);
            if (!view.BeginInPlaceEdit(reparsed)
                || !string.Equals(view.InPlaceEditText, "- 甲", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("降级后文字被改动：" + view.InPlaceEditText);
            }

            view.CancelInPlaceEdit();
            return "行首 `-` 降级为行内代码写回，文字不变并给出提示";
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// P1：标题正文落在 `# ` 之后（只走行内解析），行首标记按普通文字写回、**不**降级成行内代码；
    /// 标题里的换行被拒绝（否则第二行会变成段落）。
    /// </summary>
    private static async Task<string> HeadingLineStartLiteralAsync()
    {
        const string text = "# 原标题\n\n正文段落。\n";
        var (view, window) = await CreateViewAsync(text);
        try
        {
            string? status = null;
            view.StatusMessage += (_, message) => status = message;

            var heading = FirstBlock<HeadingBlock>(view);
            if (!view.BeginInPlaceEdit(heading))
            {
                throw new InvalidOperationException("未能进入标题的可视化编辑态");
            }

            view.InPlaceEditText = "- 破折号开头";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!view.Text.Contains("# - 破折号开头", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题正文未按普通文字写回：" + view.Text);
            }

            if (view.Text.Contains("`-`", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题落点不需要降级，却包成了行内代码：" + view.Text);
            }

            // 标题里的换行：必须拒绝（多行会把标题拆成两行，第二行变成段落）。
            var before = view.Text;
            var reparsed = FirstBlock<HeadingBlock>(view);
            if (!view.BeginInPlaceEdit(reparsed))
            {
                throw new InvalidOperationException("未能再次进入标题编辑态");
            }

            status = null;
            view.InPlaceEditText = "第一行\n第二行";
            view.CommitInPlaceEdit();
            await view.ReparseAsync();

            if (!string.Equals(view.Text, before, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("标题里的换行被写进了源码：" + view.Text);
            }

            if (status is null || !status.Contains("未写回", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("拒绝时未给出原因：" + (status ?? "（无）"));
            }

            view.CancelInPlaceEdit();
            return "标题正文的 `-` 按普通文字写回（不降级），标题内换行被拒绝";
        }
        finally
        {
            window.Close();
        }
    }

    // ───────────────────────────── 夹具 ─────────────────────────────

    /// <summary>
}
