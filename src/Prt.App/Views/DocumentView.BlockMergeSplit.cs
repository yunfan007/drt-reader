using System.Text;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Prt.App.Rendering.EditSurface;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P2 余项（⑦ 合并 / 拆分块）：编辑面里的两个结构键——
//   · `Shift+Enter` = **拆段**：从光标所在行起拆成两块（普通块用空行分隔；列表条目拆成两条同级条目）；
//   · 块首 `Backspace` = **并入上一块**：删掉两块之间的空行让段落合流（列表条目则并成一条）。
//
// 口径：
//   · 两者都**只在能安全表达时**执行：跨类型（上一块是围栏 / 标题 / 表格…）一律拒绝并说明，
//     绝不"看着像合并"却把结构改坏；
//   · 一次操作 = 一次选区替换 = **一步撤销**；
//   · 拆段会改变块数，属于有后果的操作，提交后状态栏明确告知（可 Ctrl+Z 回退）。
public partial class DocumentView : UserControl
{
    /// <summary>输入法是否正在组合文字（组合中不提交就地面）。</summary>
    private bool _imeComposing;

    /// <summary>编辑面里的纯文本（换行统一成 <c>\n</c>）。</summary>
    private static string PlainTextOf(RichTextBox editor)
        => new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd)
            .Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>光标之前的纯文本（判断"是否在块首"与"拆在哪一行"）。</summary>
    private static string TextBeforeCaret(RichTextBox editor)
        => new TextRange(editor.Document.ContentStart, editor.CaretPosition)
            .Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static int CountNewlines(string text) => text.Count(character => character == '\n');

    // ─────────────────────────────── 拆段（Shift+Enter） ───────────────────────────────

    /// <summary>Shift+Enter：从**光标所在行**起把该块拆成两块。</summary>
    private void SplitBlockAtCaret()
    {
        if (_editSession is null)
        {
            return;
        }

        SplitBlockAtLine(CountNewlines(TextBeforeCaret(_editSession.Editor)));
    }

    /// <summary>
    /// 把该块拆成两块：第一块保留光标行以上的内容，第二块从光标行起。
    /// <paramref name="lineIndex"/> = 拆点所在行号（0 起）。
    /// </summary>
    internal bool SplitBlockAtLine(int lineIndex)
    {
        if (_editBlock is not { } block || _editSession is null || _editSurfaceStyle is null)
        {
            return false;
        }

        if (lineIndex <= 0)
        {
            ReportWriteRefused(Localizer.T("reason.merge.splitstart"));
            return false;
        }

        var runs = EditSurfaceReader.Read(_editSession.Editor.Document, _editSurfaceStyle, _editSession.Baseline);
        if (!TrySplitRunsAtLine(runs, lineIndex, out var head, out var tail))
        {
            ReportWriteRefused(Localizer.T("reason.merge.splitend"));
            return false;
        }

        var headWrite = InlineMarkupWriter.TryWrite(head, MarkupTarget.BlockLines);
        if (!headWrite.Success)
        {
            ReportWriteRefused(headWrite.FailureReason);
            return false;
        }

        var tailWrite = InlineMarkupWriter.TryWrite(tail, MarkupTarget.BlockLines);
        if (!tailWrite.Success)
        {
            ReportWriteRefused(tailWrite.FailureReason);
            return false;
        }

        // 容器里（引用 / 列表条目内的块）：每一行都要补回**该块自己的**逐行前缀，
        // 否则第二块会掉出容器（"把一段拆成引用内一段 + 引用外一段"）。
        var prefix = Document?.Prefixes.PrefixOf(block.Line) ?? string.Empty;
        if (prefix.Length == 0 && block.Column > 1)
        {
            var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, block.Line));
            prefix = lineStart >= 0
                ? Editor.Text.Substring(lineStart, lineLength)[..Math.Clamp(block.Column - 1, 0, lineLength)]
                : string.Empty;
        }

        // 列表条目：第二块要带上同样的标记前缀（拆成两条同级条目），而不是掉成普通段落。
        string replacement;
        if (block is ListItemBlock && TryGetListMarkerPrefix(block.Line, out var markerPrefix, out _))
        {
            replacement = headWrite.Markup + Newline + markerPrefix + tailWrite.Markup;
        }
        else if (prefix.Length > 0)
        {
            replacement = prefix + headWrite.Markup + Newline + Newline + prefix + tailWrite.Markup;
        }
        else
        {
            replacement = headWrite.Markup + Newline + Newline + tailWrite.Markup;
        }

        EndInPlaceEditUi();
        return ReplaceBlockSource(block, replacement, Localizer.T("status.merge.split"));
    }

    /// <summary>
    /// 在"第 <paramref name="lineIndex"/> 行之前"把行内序列拆成两半。
    /// 行内模型里换行是 <c>Text</c> 且内容为 <c>\n</c>，所以按第 N 个换行符切即可。
    /// </summary>
    private static bool TrySplitRunsAtLine(
        IReadOnlyList<EditInline> runs,
        int lineIndex,
        out List<EditInline> head,
        out List<EditInline> tail)
    {
        head = new List<EditInline>();
        tail = new List<EditInline>();

        var newlines = 0;
        var split = false;
        foreach (var run in runs)
        {
            if (!split)
            {
                if (run.Kind == EditInlineKind.Text && run.Text.Contains('\n', StringComparison.Ordinal))
                {
                    // 一段文本里可能有多个换行：按第 lineIndex 个换行处切开。
                    var text = run.Text;
                    var cutIndex = -1;
                    for (var i = 0; i < text.Length; i++)
                    {
                        if (text[i] != '\n')
                        {
                            continue;
                        }

                        newlines++;
                        if (newlines == lineIndex)
                        {
                            cutIndex = i;
                            break;
                        }
                    }

                    if (cutIndex >= 0)
                    {
                        // 换行符**归块边界**，不留在任何一半里：否则头块会带着一个尾随换行，
                        // 再拼上分隔空行就成了两个空行（"第一行⏎⏎⏎第二行"）。
                        head.Add(EditInline.NewText(text[..cutIndex]));
                        var tailStart = cutIndex + 1;
                        if (tailStart < text.Length)
                        {
                            tail.Add(EditInline.NewText(text[tailStart..]));
                        }

                        split = true;
                        continue;
                    }
                }

                head.Add(run);
                continue;
            }

            tail.Add(run);
        }

        // 尾块是空的（光标停在文末）→ 没东西可拆。
        var tailText = string.Concat(tail.Where(run => run.Kind == EditInlineKind.Text).Select(run => run.Text));
        return split && tailText.Trim('\n').Length > 0;
    }

    // ─────────────────────────────── 并入上一块（块首 Backspace） ───────────────────────────────

    /// <summary>块首 Backspace：把该块并入上一块（同类型、同父、且上一块不是有围栏的结构块）。</summary>
    internal bool MergeBlockWithPrevious()
    {
        if (_editBlock is not { } block || _editSession is null)
        {
            return false;
        }

        if (TextBeforeCaret(_editSession.Editor).Length != 0)
        {
            return false;   // 不在块首：交给控件自己处理
        }

        var ordered = FlattenedBlocks();
        var index = ordered.FindIndex(candidate => ReferenceEquals(candidate, block));
        if (index <= 0)
        {
            ReportWriteRefused(Localizer.T("reason.merge.first"));
            return false;
        }

        var previous = ordered[index - 1];

        // 同父兄弟才谈得上"并入"：跨容器（比如引用里的段落与引用外的段落）合并会改变结构层级。
        TryFindParent(block, out var blockParent);
        TryFindParent(previous, out var previousParent);
        if (!ReferenceEquals(blockParent, previousParent))
        {
            ReportWriteRefused(Localizer.T("reason.merge.crosscontainer"));
            return false;
        }

        var mergeable = (block, previous) switch
        {
            (ParagraphBlock, ParagraphBlock) => true,
            (ListItemBlock, ListItemBlock) => true,
            (HeadingBlock, HeadingBlock) => true,
            _ => false,
        };

        if (!mergeable)
        {
            ReportWriteRefused(Localizer.T("reason.merge.notsamekind",
                BlockPropertyCatalog.TitleOf(previous), BlockPropertyCatalog.TitleOf(block)));
            return false;
        }

        var text = Editor.Text;
        if (!TryGetBlockSourceSpan(previous, out _, out var previousEnd)
            || !TryGetBlockSourceSpan(block, out var blockStart, out _))
        {
            ReportWriteRefused(Localizer.T("reason.merge.norange"));
            return false;
        }

        if (blockStart <= previousEnd)
        {
            ReportWriteRefused(Localizer.T("reason.merge.notadjacent"));
            return false;
        }

        // 两块之间原来是空行（`\n\n`）：**保留一个换行**，让两行成为同一块的两行（软换行）。
        // 全删掉会变成"上一段下一段"粘在一行上——那是把两段揉成一行，不是合并。
        var between = text[previousEnd..blockStart];
        var replacement = between.Contains('\n', StringComparison.Ordinal) ? Newline : string.Empty;

        var updated = string.Concat(
            text.AsSpan(0, previousEnd),
            replacement,
            text.AsSpan(blockStart));

        EndInPlaceEditUi();
        return ApplyBatchText(updated, Localizer.T("status.merge.merged"));
    }

    /// <summary>
    /// 块末 Delete：把下一块并入当前块（与块首 Backspace 对称）。
    /// <para>同父、同类型、且下一块不是有围栏的结构块；一次替换 = 一步撤销。</para>
    /// </summary>
    internal bool MergeBlockWithNext()
    {
        if (_editBlock is not { } block || _editSession is null)
        {
            return false;
        }

        if (TextBeforeCaret(_editSession.Editor).Length != PlainTextOf(_editSession.Editor).Length)
        {
            return false;   // 不在块末：交给控件自己处理
        }

        var ordered = FlattenedBlocks();
        var index = ordered.FindIndex(candidate => ReferenceEquals(candidate, block));
        if (index < 0 || index >= ordered.Count - 1)
        {
            ReportWriteRefused(Localizer.T("reason.merge.last"));
            return false;
        }

        var next = ordered[index + 1];
        TryFindParent(block, out var blockParent);
        TryFindParent(next, out var nextParent);
        if (!ReferenceEquals(blockParent, nextParent))
        {
            ReportWriteRefused(Localizer.T("reason.merge.crosscontainer"));
            return false;
        }

        var mergeable = (block, next) switch
        {
            (ParagraphBlock, ParagraphBlock) => true,
            (ListItemBlock, ListItemBlock) => true,
            (HeadingBlock, HeadingBlock) => true,
            _ => false,
        };

        if (!mergeable)
        {
            ReportWriteRefused(Localizer.T("reason.merge.notsamekind",
                BlockPropertyCatalog.TitleOf(block), BlockPropertyCatalog.TitleOf(next)));
            return false;
        }

        var text = Editor.Text;
        if (!TryGetBlockSourceSpan(block, out _, out var blockEnd)
            || !TryGetBlockSourceSpan(next, out var nextStart, out _))
        {
            ReportWriteRefused(Localizer.T("reason.merge.norange"));
            return false;
        }

        if (nextStart <= blockEnd)
        {
            ReportWriteRefused(Localizer.T("reason.merge.notadjacent"));
            return false;
        }

        var updated = string.Concat(text.AsSpan(0, blockEnd), Newline, text.AsSpan(nextStart));
        EndInPlaceEditUi();
        return ApplyBatchText(updated, Localizer.T("status.merge.mergednext"));
    }

    /// <summary>
    /// 给就地面挂上编辑期的界面挂钩（P6 把三处编辑面统一到这里）。
    /// <para>
    /// 除按键与失焦之外，还要跟踪**输入法组合**：IME 组合中失焦（例如用户点别处确认候选）
    /// 不能当成"编辑结束"去提交——那会把半截拼音写进文档。
    /// </para>
    /// </summary>
    private void AttachEditSurfaceHandlers(RichTextBox editor)
    {
        editor.LostKeyboardFocus += OnEditSurfaceLostFocus;
        editor.PreviewKeyDown += OnEditSurfaceKeyDown;
        TextCompositionManager.AddTextInputStartHandler(editor, OnImeCompositionStart);
        TextCompositionManager.AddTextInputUpdateHandler(editor, OnImeCompositionUpdate);
        editor.TextInput -= OnImeTextInput;
        editor.TextInput += OnImeTextInput;

        // 组合结束没有一个独立的"完成"路由事件，改用命令层与文本输入两条路兜底：
        // CompositionTarget 结束时会走 TextInput（组合结果一次交进来），
        // 另外 Esc / 失焦也会结束组合——那两处各自清标志（见 OnEditSurfaceKeyDown 与 CancelInPlaceEdit）。
        editor.AddHandler(LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => _imeComposing = false));
    }

    private void OnImeCompositionStart(object sender, TextCompositionEventArgs e) => _imeComposing = true;

    private void OnImeCompositionUpdate(object sender, TextCompositionEventArgs e) => _imeComposing = true;

    /// <summary>组合结果作为一次普通文本输入交进来时，组合已经结束。</summary>
    private void OnImeTextInput(object sender, TextCompositionEventArgs e) => _imeComposing = false;

    /// <summary>
    /// 现在能不能提交就地面（§4.8 第 6 行：**IME 组合中不提交、拖放中不提交**）。
    /// 不允许时给出可读原因并返回 false。
    /// </summary>
    private bool CanCommitEditSurface()
    {
        if (_imeComposing)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.merge.ime"));
            return false;
        }

        if (_dragInProgress)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.merge.dragging"));
            return false;
        }

        return true;
    }

    /// <summary>自检用：等价于"输入法开始 / 结束组合"（无头环境造不出真 IME）。</summary>
    internal void SetImeComposingForTest(bool composing) => _imeComposing = composing;

    /// <summary>自检用：等价于"拖放进行中"。</summary>
    internal bool ImeComposingForTest => _imeComposing;

    /// <summary>自检用：等价于在编辑面里按 Shift+Enter（拆点由行号给出）。</summary>
    internal bool SplitBlockAtLineForTest(int lineIndex) => SplitBlockAtLine(lineIndex);

    /// <summary>自检用：把就地面里的光标放到块首（等价于用户按 Home / 点在块首）。</summary>
    internal void PlaceInPlaceCaretAtStartForTest()
    {
        if (_editSession is not null)
        {
            _editSession.Editor.CaretPosition = _editSession.Editor.Document.ContentStart;
        }
    }
}
