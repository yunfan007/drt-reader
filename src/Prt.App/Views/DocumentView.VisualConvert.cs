using System.Windows.Controls;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 预览「此块（可视编辑）」：把源码栏「这一行」的能力（改块类型 / 整块上下移动）
// 搬到预览右键菜单上——不依赖源码栏，也能就地改变块的角色与顺序。
//
// 复用 LineEdit 的纯文本换算 + ApplyEdit 的「选区替换」写回（保留撤销栈、触发重解析），
// 与源码栏「这一行」走同一条修改管线，行为一致。
public partial class DocumentView : UserControl
{
    /// <summary>就地改写最后点击块的类型（段落 / 标题 / 列表 / 引用 / 代码）。</summary>
    private static bool SupportsBlockRoleEdit(PrtBlock block)
        => block is ParagraphBlock or HeadingBlock or ListItemBlock;

    private bool BlockSpansMultipleSourceLines(PrtBlock block)
    {
        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            return true;
        }

        var contentStart = lineStart + Math.Clamp(block.Column - 1, 0, lineLength);
        var contentEnd = GetBlockContentEnd(text, block);
        if (contentEnd <= contentStart)
        {
            return true;
        }

        // 不能直接用「contentEnd > 本行末尾」判多行：GetBlockContentEnd 对单行段落的回退值
        // 会含行尾换行，永远大于本行末尾。正确做法是取本块源文并去掉行尾换行后，
        // 看是否还残留换行符——残留即真跨行。
        var raw = text.Substring(contentStart, contentEnd - contentStart).TrimEnd('\r', '\n');
        return raw.Contains('\n', StringComparison.Ordinal);
    }

    /// <summary>就地改写最后点击块的类型（段落 / 标题 / 列表 / 引用 / 代码）。</summary>
    internal void ApplyBlockKind(PrtBlock block, LineKind kind)
    {
        if (block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
            return;
        }

        if (!SupportsBlockRoleEdit(block) || BlockSpansMultipleSourceLines(block))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.convert.multiline"));
            return;
        }

        var text = Editor.Text;
        var (lineStart, lineLength) = GetLineSpan(text, block.Line);
        if (lineStart < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.nosourceline"));
            return;
        }

        var caret = lineStart + Math.Clamp(block.Column - 1, 0, lineLength);
        var result = LineEdit.Apply(text, caret, kind);
        if (result is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.convert.alreadyform"));
            return;
        }

        ApplyEdit(result.Value);
        StatusMessage?.Invoke(this, Localizer.T("status.convert.rewritten", Label(kind)));
    }

    /// <summary>在预览中把最后点击块上移（delta &lt; 0）或下移（delta &gt; 0）一个位置。</summary>
    internal void ApplyBlockMove(PrtBlock? block, int delta)
    {
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
            return;
        }

        if (delta == 0)
        {
            return;
        }

        // 用**块移动手术**而不是"行交换"（P6 修）：行交换只对"两行紧挨着"的块成立，
        // 遇到块间空行会把空行吃掉、把两段粘成一段，跨行块与容器更是直接错位。
        // MoveBlockTo 处理块区间、容器前缀与空行分隔，且一次操作 = 一步撤销。
        var ordered = FlattenedBlocks();
        var index = ordered.FindIndex(candidate => ReferenceEquals(candidate, block));
        if (index < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.notinlayout"));
            return;
        }

        var targetIndex = index + (delta < 0 ? -1 : 1);
        if (targetIndex < 0 || targetIndex >= ordered.Count)
        {
            StatusMessage?.Invoke(this, Localizer.T(delta < 0 ? "status.move.first" : "status.move.last"));
            return;
        }

        var neighbour = ordered[targetIndex];
        TryFindParent(block, out var parent);
        TryFindParent(neighbour, out var neighbourParent);
        if (!ReferenceEquals(parent, neighbourParent))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.move.crosscontainer"));
            return;
        }

        var placement = delta < 0 ? BlockDropPlacement.Before : BlockDropPlacement.After;
        if (!MoveBlockTo(block, neighbour, placement, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }
}