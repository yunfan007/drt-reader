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
    /// <paramref name="allowFreeTextFallback"/> 为真时（章节标题），参数不存在则回退到
    /// 块头类型名之后的自由文本；为假时（插图题注）**不猜测来源**，直接拒绝并提示改源码——
    /// 宁可让用户多走一步，也不猜错位置把正文改坏。
    /// </para>
    /// <para>
    /// 定位优先问**解析器产出的块头区间**（<see cref="PrtBlock.BlockHeader"/>，P0.1 起）；
    /// 元数据不可用（没有元数据，或该行带容器前缀、下标口径与本行不同源）时才回退到
    /// <see cref="BlockHeaderReader"/> 的现场扫描。两条路径的结果由自检用例逐条对照。
    /// </para>
    /// </summary>
    private bool TryGetParameterValueRange(
        PrtBlock block,
        string parameterName,
        bool allowFreeTextFallback,
        out int start,
        out int end,
        out bool quoted,
        out string reason)
    {
        start = 0;
        end = 0;
        quoted = false;
        reason = string.Empty;

        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var line = text.Substring(lineStart, lineLength);

        // 1) 解析器产出的块头区间：行号对得上、且下标与**这一行**文本对得上时直接用它，不再扫字符串。
        //    `Matches` 挡的是带容器前缀的块（`> ::: figure …`）——那些块由去掉前缀后的子文本解析，
        //    下标与这里的原始行错开若干字符（逐行前缀区间属 P0.2），此时走回退扫描。
        if (block.BlockHeader is { } header && header.Line == block.Line && header.Matches(line))
        {
            return TryGetParameterValueRangeFromMetadata(
                header,
                lineStart,
                lineLength,
                parameterName,
                allowFreeTextFallback,
                out start,
                out end,
                out quoted,
                out reason);
        }

        // 2) 回退：块头参数（值可带引号，也可不带）。扫描逻辑在 Prt.Core 的 BlockHeaderReader 里，
        //    与解析器共用同一份实现——各扫各的迟早会把值定位到别的参数里。
        if (BlockHeaderReader.TryGetParameterValueRange(line, parameterName, out var valueStart, out var valueLength, out var isQuoted))
        {
            start = lineStart + valueStart;
            end = start + valueLength;
            quoted = isQuoted;
            return end >= start;
        }

        if (line.Contains(parameterName + "=", StringComparison.OrdinalIgnoreCase))
        {
            reason = Localizer.T("reason.preview.paramnolocate", parameterName);
            return false;
        }

        if (!allowFreeTextFallback)
        {
            reason = Localizer.T("reason.preview.parammissing", parameterName);
            return false;
        }

        // 3) 块头类型名之后的自由文本（`::: section 我的标题`）：同样收在 BlockHeaderReader 里。
        if (!line.TrimStart().StartsWith(":::", StringComparison.Ordinal))
        {
            reason = Localizer.T("reason.preview.headingsource");
            return false;
        }

        if (!BlockHeaderReader.TryGetFreeTextRange(line, out var freeTextStart, out _))
        {
            reason = Localizer.T("reason.preview.headinginnerline");
            return false;
        }

        start = lineStart + freeTextStart;
        end = lineStart + lineLength;
        return end > start;
    }

    /// <summary>
    /// 用**块头区间元数据**定位参数值：与回退扫描给出的区间逐字一致（自检有对照用例），
    /// 拒绝时的原因文案也逐字相同——界面不会因为"走了哪条路"而给出不同说法。
    /// </summary>
    private static bool TryGetParameterValueRangeFromMetadata(
        BlockHeaderSpan header,
        int lineStart,
        int lineLength,
        string parameterName,
        bool allowFreeTextFallback,
        out int start,
        out int end,
        out bool quoted,
        out string reason)
    {
        start = 0;
        end = 0;
        quoted = false;
        reason = string.Empty;

        // 参数在：取值区间可用就用它；不可用（引号未闭合、裸值为空）时给出与回退路径同一句原因。
        if (header.Find(parameterName) is { IsFlag: false } parameter)
        {
            if (parameter.HasValue && (parameter.ValueLength > 0 || parameter.Quoted))
            {
                start = lineStart + parameter.ValueStart;
                end = start + parameter.ValueLength;
                quoted = parameter.Quoted;
                return true;
            }

            reason = Localizer.T("reason.preview.paramnolocate", parameterName);
            return false;
        }

        // 参数不在（或只是个没有值的裸标志）：与"没有该参数"同一条路。
        if (!allowFreeTextFallback)
        {
            reason = Localizer.T("reason.preview.parammissing", parameterName);
            return false;
        }

        if (header.FreeText is not { ValueLength: > 0 } freeText)
        {
            // 拿得到元数据即说明这一行确实是 `:::` 起始行，剩下唯一可能就是标题来自块内标题行。
            reason = Localizer.T("reason.preview.headinginnerline");
            return false;
        }

        start = lineStart + freeText.ValueStart;
        end = lineStart + lineLength;
        return end > start;
    }

    /// <summary>取消就地编辑：源码不动，恢复该块的渲染内容。</summary>
    internal void CancelInPlaceEdit()    {
        if (_editBlock is null)
        {
            return;
        }

        EndInPlaceEditUi();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.cancelled"));
    }

    /// <summary>拆除编辑态的界面痕迹（滚动解锁、容器交还渲染），字段全部复位。</summary>
    private void EndInPlaceEditUi()
    {
        Preview.SetScrollLocked(false);

        if (_editSession is not null)
        {
            _editSession.Editor.LostKeyboardFocus -= OnEditSurfaceLostFocus;
            _editSession.Editor.PreviewKeyDown -= OnEditSurfaceKeyDown;
        }

        _editRestore?.Invoke();
        _editRestore = null;
        _editSession = null;
        _editSurfaceStyle = null;
        _editCell = null;
        _editBlock = null;
    }

    /// <summary>编辑面内按键：Ctrl+Enter 提交；Esc 取消；Shift+Enter 拆段；块首 Backspace 并入上一块。</summary>
    /// <summary>
    /// 提交当前编辑并进入相邻块：段末右箭头 → 下一块块首，段首左箭头 → 上一块块末。
    /// <para>
    /// 写回失败时留在原编辑态（与提交路径同一口径），不把用户的光标挪走。
    /// 块按文档顺序取，容器内块与顶层块同序，因此列表条目、引用内段落也能连续走。
    /// </para>
    /// </summary>
    private async Task<bool> MoveToAdjacentBlock(bool forward)
    {
        if (_editBlock is not { } block || _editSession is null)
        {
            return false;
        }

        var currentLine = block.Line;
        var currentEnd = block.EndLine;

        CommitInPlaceEdit();

        // 提交触发的是后台重解析；等它落地再取新块，否则 IsParseInProgress 会把进入动作挡回去。
        for (var wait = 0; wait < 200 && IsParseInProgress; wait++)
        {
            await Task.Delay(10);
        }

        if (IsEditingInPlace)
        {
            return false;   // 写回被拒：留在原处让用户改，不跳走
        }

        var ordered = FlattenedBlocks();
        var target = forward
            ? ordered.FirstOrDefault(candidate => candidate.Line > currentEnd)
            : ordered.LastOrDefault(candidate => candidate.EndLine < currentLine);

        if (target is null)
        {
            return false;   // 文档首 / 末：不循环，交给上层（状态栏已有当前位置）
        }

        if (!BeginInPlaceEdit(target) || _editSession is null)
        {
            return false;
        }

        _editSession.Editor.CaretPosition = forward
            ? _editSession.Editor.Document.ContentStart
            : _editSession.Editor.Document.ContentEnd;
        _editSession.Editor.Focus();
        return true;
    }

    /// <summary>自检用：等价于在段末按右箭头 / 段首按左箭头。</summary>
    internal Task<bool> MoveToAdjacentBlockForTest(bool forward) => MoveToAdjacentBlock(forward);

    /// <summary>自检用：当前正在编辑的源块（不在编辑态为 null）。</summary>
    internal PrtBlock? EditingBlockForTest => _editBlock;

    private async void OnEditSurfaceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelInPlaceEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            CommitInPlaceEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            // Shift+Enter = 拆段（块数会变，动作后状态栏说明可撤销）。
            e.Handled = true;
            SplitBlockAtCaret();
        }
        else if (e.Key == Key.Tab && _editCell is not null && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            // 单元格内 Tab / Shift+Tab = 提交本格并进下一格（WPS / Excel 的连续录入手势）。
            // 编辑面是 RichTextBox，Tab 默认会插入制表符或把焦点移走，必须接管。
            e.Handled = true;
            MoveToAdjacentCell(backwards: Keyboard.Modifiers == ModifierKeys.Shift);
        }
        else if (e.Key == Key.Back
                 && Keyboard.Modifiers == ModifierKeys.None
                 && _editSession is not null
                 && TextBeforeCaret(_editSession.Editor).Length == 0)
        {
            // 块首 Backspace = 并入上一块（不能合并时给出原因，绝不默默改结构）。
            e.Handled = true;
            MergeBlockWithPrevious();
        }
        else if (e.Key == Key.Delete
                 && Keyboard.Modifiers == ModifierKeys.None
                 && _editSession is not null
                 && _editSession.Editor.Selection.IsEmpty
                 && TextBeforeCaret(_editSession.Editor).Length == PlainTextOf(_editSession.Editor).Length)
        {
            // 块末 Delete = 并入下一块（与块首 Backspace 对称）。
            e.Handled = true;
            MergeBlockWithNext();
        }
        else if (e.Key == Key.Right
                 && Keyboard.Modifiers == ModifierKeys.None
                 && _editSession is not null
                 && _editSession.Editor.Selection.IsEmpty
                 && TextBeforeCaret(_editSession.Editor).Length == PlainTextOf(_editSession.Editor).Length)
        {
            // 段末右箭头 = 提交并进入下一块块首（跨块连续光标）。
            e.Handled = true;
            await MoveToAdjacentBlock(forward: true);
        }
        else if (e.Key == Key.Left
                 && Keyboard.Modifiers == ModifierKeys.None
                 && _editSession is not null
                 && _editSession.Editor.Selection.IsEmpty
                 && TextBeforeCaret(_editSession.Editor).Length == 0)
        {
            // 段首左箭头 = 提交并进入上一块块末（反向跨块）。
            e.Handled = true;
            await MoveToAdjacentBlock(forward: false);
        }
    }

    private void OnEditSurfaceLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // P6（§4.8 第 6 行）：输入法组合中失焦不是"编辑结束"——把焦点要回来，让组合继续。
        // （用户点别处确认候选时也会触发失焦，直接提交会把半截拼音写进文档。）
        if (_imeComposing)
        {
            _editSession?.Editor.Focus();
            return;
        }

        // 打开编辑面自带的右键菜单会把键盘焦点临时移进 ContextMenu：这属于编辑面内部操作，
        // 不是「点击外部提交」。若不拦截，菜单一弹出编辑器就失焦 → 原地提交 → 编辑态被当场拆除。
        if (FocusMovedToContextMenu(e))
        {
            return;
        }

        // 令牌载荷小面板（模态）同样属于编辑面内部操作：它一打开编辑面必然失焦，
        // 若按"点击外部"提交，用户还没改完载荷就已经写回并拆掉了编辑态。
        if (_tokenPanelOpen)
        {
            return;
        }

        CommitInPlaceEdit();
    }

    /// <summary>失焦原因是否为「焦点进入了某个右键菜单」。</summary>
    private static bool FocusMovedToContextMenu(KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not DependencyObject focused)
        {
            return false;
        }

        for (DependencyObject? current = focused; current is not null;)
        {
            if (current is ContextMenu)
            {
                return true;
            }

            var parent = LogicalTreeHelper.GetParent(current);
            if (parent is null && current is Visual or System.Windows.Media.Media3D.Visual3D)
            {
                parent = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }

            current = parent;
        }

        return false;
    }

    /// <summary>
    /// 计算该块在源码中的**可替换区间**。
    /// <para>
    /// 起点一律以**块自身的列号**为基准：顶层块的列号为 1（即行首），而位于容器内的块
    /// （如引用块里的段落）其列号已经跳过了 <c>&gt; </c> 之类的前缀——因此编辑容器内的块
    /// 不会吃掉前缀、不会破坏容器结构。
    /// </para>
    /// <para>
    /// 标题：再跳过 <c>#</c> 与空格（保留层级标记）；列表条目：再跳过列表与任务标记
    /// （保留层级、序号与勾选状态）；段落：替换到该块最后一个内容字符为止（尾随空行留给源码）。
    /// </para>
    /// </summary>
    private bool TryGetReplaceRange(PrtBlock block, out int start, out int end, out string reason)
    {
        start = 0;
        end = 0;
        reason = string.Empty;

        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.preview.nolinesource");
            return false;
        }

        var line = text.Substring(lineStart, lineLength);
        var offset = Math.Clamp(block.Column - 1, 0, line.Length);

        if (block is HeadingBlock)
        {
            offset = SkipWhile(line, offset, static c => char.IsWhiteSpace(c));
            offset = SkipWhile(line, offset, static c => c == '#');
            offset = SkipWhile(line, offset, static c => char.IsWhiteSpace(c));
            start = lineStart + offset;
            end = lineStart + lineLength;
            return end > start;
        }

        if (block is ListItemBlock)
        {
            offset = SkipListMarker(line, SkipWhile(line, offset, static c => c == ' '));
            start = lineStart + offset;
            end = lineStart + lineLength;
            return end > start;
        }

        var contentStart = lineStart + offset;
        var contentEnd = GetBlockContentEnd(text, block);
        if (contentEnd <= contentStart)
        {
            reason = Localizer.T("reason.preview.badspan");
            return false;
        }

        var trimmed = text.Substring(contentStart, contentEnd - contentStart).TrimEnd();
        if (block.Column > 1 && trimmed.Contains('\n', StringComparison.Ordinal))
        {
            // 容器内的跨行块：每一行都要带前缀（`> ` 等），而写回只能整体替换一次，
            // 无法把前缀逐行补回。此时宁可拒绝，也不能改写出错误的结构。
            reason = Localizer.T("reason.preview.multilineprefix");
            return false;
        }

        start = contentStart;
        end = contentStart + trimmed.Length;
        return end > start;
    }

    /// <summary>
    /// 取本块自有内容的结束字符下标（不含尾随换行）。
    /// <para>
    /// 优先用解析器回填的 <see cref="PrtNode.EndLine"/>——它精确表示「本块消费到哪一行」。
    /// 仅在 EndLine 未知（0）时才退回「下一个块的行首」：那在「本块之后紧跟容器结束围栏」
    /// （如 `::: note` 内只有一个段落）时会多算，把围栏一并替换掉。
    /// </para>
    /// </summary>
    private int GetBlockContentEnd(string text, PrtBlock block)
    {
        if (block.EndLine >= block.Line)
        {
            var (endLineStart, endLineLength) = GetLineSpan(text, block.EndLine);
            if (endLineStart >= 0)
            {
                return endLineStart + endLineLength;
            }
        }

        var (blockEnd, _) = BlockSourceEnd(block);
        return blockEnd;
    }

    /// <summary>从指定下标起按谓词连续跳过若干字符。</summary>
    private static int SkipWhile(string line, int from, Func<char, bool> predicate)
    {
        var index = from;
        while (index < line.Length && predicate(line[index]))
        {
            index++;
        }

        return index;
    }

    // ───────────────────────── 逐字内容块（代码 / 公式）的源区间 ─────────────────────────

    /// <summary>逐字块的正文字符区间与围栏形态。</summary>
    /// <param name="Start">正文起点（首行围栏之后）。</param>
    /// <param name="End">正文终点（结束围栏之前）。</param>
    /// <param name="IsBacktickFence">是否代码围栏（``` / ~~~）；<c>false</c> 表示 <c>:::</c> 围栏。</param>
    /// <param name="Marker">围栏标记字符（代码围栏为 ` 或 ~）。</param>
    /// <param name="OpenerLine">首行围栏的行号。</param>
    /// <param name="CloserLine">结束围栏的行号；<c>-1</c> 表示未闭合（一直到文末）。</param>
    private readonly record struct VerbatimBody(
        int Start,
        int End,
        bool IsBacktickFence,
        char Marker,
        int OpenerLine,
        int CloserLine);

    /// <summary>把任意换行统一为 LF（编辑器读出的文本用 CRLF 表示行内换行）。</summary>
    private static string ToLineFeedOnly(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>
    /// 计算代码块 / 公式块的**正文字符区间**。
    /// <para>
    /// 只替换围栏之间的正文，围栏行本身不动——因此代码块的语言标记、公式块的 `id` / `caption`
    /// 都不会被编辑影响。结束围栏的判定与 <c>ParsingHelpers.ParseFenceLine</c> 严格一致
    /// （缩进不超过 3 的 <c>:::</c>，其内容为空或为 <c>end[…]</c>），否则正文里出现 <c>:::</c>
    /// 就会被误当成结束而算错区间。
    /// </para>
    /// </summary>
}
