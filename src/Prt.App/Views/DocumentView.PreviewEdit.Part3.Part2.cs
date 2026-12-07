using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Rendering.EditSurface;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 预览的块级操作与就地编辑（DocumentView 的 partial；D-06）。
//
// 编辑模型（2026-09-29 定案，替代原「编辑源码文本框」的做法）：
//   双击预览中的块 → 该块原地变为**富文本编辑面**，其字体、字号、颜色、行高与最终渲染完全一致
//   （所见即所得）；编辑期锁定预览滚动，被编辑的容器因此不会被虚拟化回收。
//
//   提交时把编辑面回读为中性模型，经 InlineMarkupWriter 写回 PRT 行内标记，
//   以「选区替换」落入源码栏（保留 TextBox 撤销栈 → 一次提交 = 一步撤销），随后立即重新解析渲染。
//   写回前会做**回读自检**：若内容无法用行内语法安全表达（如行首 `//`、`- `），
//   则拒绝写回并保留编辑态，绝不把用户内容悄悄改写成别的结构。
public partial class DocumentView : UserControl
{
    private bool TryGetVerbatimBody(PrtBlock block, out VerbatimBody body, out string reason)
    {
        body = default;
        reason = string.Empty;

        var text = Editor.Text;
        var openerLine = Math.Max(1, block.Line);
        var (openerStart, openerLength) = GetLineSpan(text, openerLine);
        if (openerStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var opener = text.Substring(openerStart, openerLength).TrimStart();
        var isBacktickFence = opener.StartsWith("```", StringComparison.Ordinal)
                              || opener.StartsWith("~~~", StringComparison.Ordinal);

        // 围栏标记优先取**解析器**记下的那个（P4 收尾：围栏区间元数据）；只在它与首行不一致时
        // 才退回现场取字符——那种不一致只可能出现在"源码刚被改、块对象还没重解析"的瞬态。
        var marker = '\0';
        if (isBacktickFence)
        {
            marker = block is CodeBlock { FenceMarker: '`' or '~' } parsed && parsed.FenceMarker == opener[0]
                ? parsed.FenceMarker
                : opener[0];
        }

        var lineCount = CountLines(text);
        var firstLine = openerLine + 1;
        var closerLine = -1;
        for (var line = firstLine; line <= lineCount; line++)
        {
            var (lineStart, lineLength) = GetLineSpan(text, line);
            if (lineStart < 0)
            {
                break;
            }

            if (IsCloserLine(text.Substring(lineStart, lineLength), isBacktickFence, marker))
            {
                closerLine = line;
                break;
            }
        }

        var lastLine = closerLine > 0 ? closerLine - 1 : lineCount;
        var (contentStart, _) = GetLineSpan(text, Math.Min(firstLine, lineCount));
        if (contentStart < 0)
        {
            contentStart = text.Length;
        }

        var contentEnd = contentStart;
        if (lastLine >= firstLine)
        {
            var (lastStart, lastLength) = GetLineSpan(text, lastLine);
            if (lastStart >= 0)
            {
                contentEnd = lastStart + lastLength;
            }
        }

        body = new VerbatimBody(contentStart, contentEnd, isBacktickFence, marker, openerLine, closerLine);
        return true;
    }

    /// <summary>某一行是否会结束当前围栏（与解析器的判定保持一致）。</summary>
    private static bool IsCloserLine(string lineText, bool isBacktickFence, char marker)
    {
        if (isBacktickFence)
        {
            // 与 BlockParser.ParseCodeFence 一致：TrimStart 后前三字符等于围栏字符。
            var trimmedFence = lineText.TrimStart();
            return trimmedFence.Length >= 3
                   && trimmedFence[0] == marker
                   && trimmedFence[1] == marker
                   && trimmedFence[2] == marker;
        }

        // 与 ParsingHelpers.ParseFenceLine 一致：前导空格不超过 3 才视为「行首」。
        var indent = 0;
        while (indent < lineText.Length && lineText[indent] == ' ')
        {
            indent++;
        }

        if (indent > 3)
        {
            return false;
        }

        var trimmed = lineText[indent..];
        if (!trimmed.StartsWith(":::", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = trimmed[3..].Trim();
        return rest.Length == 0
               || string.Equals(rest, "end", StringComparison.Ordinal)
               || rest.StartsWith("end ", StringComparison.Ordinal);
    }

    /// <summary>
    /// 代码正文里出现围栏行时的写回路径（§4.6，P4）：把**整块**重写为另一种围栏标记。
    /// <para>
    /// 为什么是"换标记"而不是"加长"：标准 8.2 / 8.7 把结束行定义为"行首三个同种字符"，
    /// 与起始行长度无关，所以 4 个反引号照样会被正文里的 3 个反引号闭合。三种标记里
    /// ` 与 ~ 都可以起围栏，正文只要没占用另一种就能装下；两种都被正文占用时确实无法表达
    ///（与"正文里成对反引号"同类），此时**拒绝并说明**。
    /// </para>
    /// <para>整块重写（首行围栏 + 正文 + 结束围栏）是一次选区替换：**一步撤销**。</para>
    /// </summary>
}
