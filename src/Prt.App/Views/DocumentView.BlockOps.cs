using System.Text;
using System.Windows;
using System.Windows.Controls;
using Perisc.Safety;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 整块操作（DocumentView 的 partial）：把源码栏能做的「整块」动作搬进预览右键菜单。
//
// 口径与「就地源码编辑」一致——所有操作都落在**块自己的源码区间**上
// （TryGetBlockSourceSpan：块首行行首 → 本块内容末尾，由解析器回填的 EndLine 决定）：
//   · 与在源码栏里手工改等价（同一份文本、同一个撤销栈，一次操作 = 一步撤销）；
//   · 不改变视图模式；
//   · 区间口径只有一处，避免"删块只删掉标题行""插入段落落到容器外"这类把区间算错的毛病。
//
// 剪贴板与源码栏走同一个收口（SafeRuntime.Device，经 SRT 申报）——不新开绕过通道。
public partial class DocumentView : UserControl
{
    /// <summary>取该块的源码文本（含块头行与结束围栏）。定位不到时返回 null。</summary>
    internal string? BlockSourceText(PrtBlock block)
        => TryGetBlockSourceSpan(block, out var start, out var end)
            ? Editor.Text.Substring(start, end - start)
            : null;

    /// <summary>把该块的源码整段替换为 <paramref name="replacement"/>（一次撤销 = 一步）。</summary>
    internal bool ReplaceBlockSource(PrtBlock block, string replacement, string statusMessage)
    {
        if (!TryGetBlockSourceSpan(block, out var start, out var end))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.norange"));
            return false;
        }

        ReplaceSourceRange(start, end - start, replacement, statusMessage);
        return true;
    }

    /// <summary>
    /// 用文档级替换改写一段源码，并在替换后把选区收到插入内容末尾的合法偏移。
    /// <para>
    /// 不再走「先 Select 再 SelectedText」：替换后文本长度变化时，AvalonEdit 可能拿旧文档
    /// 长度校验选区/光标，偶发 <c>ArgumentOutOfRangeException: 0 &lt;= offset &lt;= 旧长度</c>。
    /// 与块选区批量写入（<c>ApplyBatchText</c>）同一口径：文档级 <c>Document.Replace</c>
    /// 只记一次撤销，随后显式把选区钳回新文档范围。
    /// </para>
    /// </summary>
    private void ReplaceSourceRange(int start, int length, string replacement, string statusMessage)
    {
        var normalized = NormalizeNewlines(replacement);
        Editor.Document.Replace(start, length, normalized);
        Editor.Select(Math.Min(start + normalized.Length, Editor.Document.TextLength), 0);
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, statusMessage);
    }

    /// <summary>
    /// 在该块源码之后插入文本。
    /// <para>
    /// 落点取**本块内容的末尾**（而不是"下一个块的行首"）：块位于容器内且是容器最后一块时，
    /// 后者会把新段落插到容器**外面**；前者才落在容器内、结束围栏之前。
    /// 带前缀的容器（引用块等）按本块自己的前缀给新段落补前缀。
    /// </para>
    /// </summary>
    internal bool InsertAfterBlock(PrtBlock block, string text, string statusMessage)
    {
        if (!TryGetBlockSourceSpan(block, out _, out var end))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.norange"));
            return false;
        }

        var newline = Editor.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        // 容器内（列号 > 1）：新行要带同样的逐行前缀，否则会掉出容器结构。
        var prefix = string.Empty;
        if (block.Column > 1)
        {
            var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, block.Line));
            if (lineStart >= 0)
            {
                var line = Editor.Text.Substring(lineStart, lineLength);
                prefix = line.Substring(0, Math.Clamp(block.Column - 1, 0, line.Length));
            }
        }

        var inserted = BlockEdit.BuildInsertion(text, newline, prefix, paragraphBreak: AllowsBlankLine(block));
        ReplaceSourceRange(end, 0, inserted, statusMessage);
        return true;
    }

    /// <summary>
    /// 该块所在的容器能否容忍"插入内容与它之间隔一个空行"。
    /// <para>
    /// 顶层与**围栏容器**可以（空行就是段落边界）；**引用块与列表**不行——
    /// 解析器遇到空行即停止收集该容器的续行，插进去的内容会被挤到容器外面。
    /// </para>
    /// </summary>
    private bool AllowsBlankLine(PrtBlock block)
    {
        if (block is ListItemBlock || block is ListBlock)
        {
            return false;
        }

        TryFindParent(block, out var parent);
        return parent is not (QuoteBlock or ListBlock or ListItemBlock);
    }

    /// <summary>
    /// 删除整块。区间含该块**整棵子树**（章节 / 容器由解析器的 EndLine 决定），
    /// 并顺带吃掉一个相邻换行，避免每删一次就多留一行空行。
    /// </summary>
    internal bool DeleteBlock(PrtBlock block, string? statusMessage = null)
    {
        if (!TryGetBlockSourceSpan(block, out var start, out var end))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.norange"));
            return false;
        }

        var text = Editor.Text;

        // 删除范围要连同相邻的那个换行一起吃掉，否则每删一块就多留一行空行。
        (start, end) = BlockEdit.WidenDeleteRange(text, start, end);

        if (end <= start)
        {
            return false;
        }

        ReplaceSourceRange(start, end - start, string.Empty, statusMessage ?? Localizer.T("status.block.deleted"));
        return true;
    }

    /// <summary>
    /// 整块缩进 / 反缩进（层级）：对块内每个**非空行**加两个空格或去掉最多两个前导空格。
    /// <para>
    /// 与源码栏里手工缩进等价：列表条目由此成为嵌套子项、容器内的内容随之整体右移；
    /// 空行不动，避免留下尾随空白。
    /// </para>
    /// </summary>
    internal bool IndentBlock(PrtBlock block, bool deeper)
    {
        if (BlockSourceText(block) is not { } source)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.norange"));
            return false;
        }

        return ReplaceBlockSource(block, BlockEdit.Indent(source, deeper), Localizer.T(deeper ? "status.block.indented" : "status.block.outdented"));
    }

    /// <summary>把该块换成一条分隔线（`---`）：源码栏里的对应写法是整行替换。</summary>
    internal bool ConvertBlockToThematicBreak(PrtBlock block)
        => ReplaceBlockSource(block, "---", Localizer.T("status.block.thematic"));

    // ───────────────────────────── 剪贴板（经 SRT，与源码栏同一收口） ─────────────────────────────

    /// <summary>把整块源码写进剪贴板。</summary>
    internal bool CopyBlockToClipboard(PrtBlock block)
    {
        if (BlockSourceText(block) is not { } source)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.norange"));
            return false;
        }

        if (!SafeRuntime.Device.SetClipboardText(source, Localizer.T("clip.copy.blocks")).Executed)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.clip.denied"));
            return false;
        }

        StatusMessage?.Invoke(this, Localizer.T("status.clip.copied"));
        return true;
    }

    /// <summary>剪切整块：先写剪贴板，**成功之后**才删除（不得出现"剪掉了却没进剪贴板"）。</summary>
    internal bool CutBlockToClipboard(PrtBlock block)
    {
        if (!CopyBlockToClipboard(block))
        {
            return false;
        }

        return DeleteBlock(block, Localizer.T("status.clip.cut"));
    }

    /// <summary>把剪贴板文本插入到该块之后（容器内则落在容器内）。</summary>
    internal bool PasteAfterBlock(PrtBlock block)
    {
        var read = SafeRuntime.Device.GetClipboardText(Localizer.T("clip.paste.after"));
        if (!read.Executed || read.Value is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.clip.empty"));
            return false;
        }

        return InsertAfterBlock(block, read.Value, Localizer.T("status.clip.pasted"));
    }

    /// <summary>
    /// 供窗口级快捷键使用：对"最后点击的块"提高 / 降低层级（`Tab` / `Shift+Tab`）。
    /// 没有目标块时返回 false，调用方据此不吞掉按键。
    /// </summary>
    internal bool TryIndentLastClickedBlock(bool deeper)
    {
        if (_lastPreviewBlock is not { } block || block.Line <= 0)
        {
            return false;
        }

        return IndentBlock(block, deeper);
    }
}
