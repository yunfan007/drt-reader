using System.Windows.Controls;
using Prt.Core.Structure;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P4（§4.7 第 3 行）：脚注面板——列出 + 新建 + 插入。
//
// 口径：脚注是**行内**令牌 `[^注文]`（编号按出现顺序自动生成，不是写死的 `[^1]`），
// 因此"插入脚注"就是把 `[^正文]` 写到光标处（光标不在编辑器里时写在落点块末尾）。
// 一次插入 = 一次选区替换 = 一步撤销。
public partial class DocumentView : UserControl
{
    /// <summary>打开脚注面板；用户点了「插入脚注」时把令牌写进正文。</summary>
    internal bool ShowFootnotePanel()
    {
        var footnotes = Document?.Structure.Footnotes ?? [];
        var block = _lastPreviewBlock;
        var caretInSource = IsSourcePaneVisible && Editor.IsKeyboardFocusWithin;
        var target = caretInSource
            ? "源码栏光标处"
            : block is { Line: > 0 } ? "落点块末尾" : "文档末尾";

        var window = new FootnotePanelWindow(footnotes, target, System.Windows.Window.GetWindow(this));
        if (window.ShowDialog() != true || window.InsertText is not { Length: > 0 } text)
        {
            return false;
        }

        return InsertFootnote(text, block);
    }

    /// <summary>把 `[^正文]` 插入光标处（没有光标则插到落点块末尾 / 文档末尾）。</summary>
    internal bool InsertFootnote(string text, PrtBlock? block, bool atSourceCaret = true)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            StatusMessage?.Invoke(this, "脚注内容为空，没有插入。");
            return false;
        }

        // 标准 7.2：脚注是**行内**就地声明 `^[注文]`（脱字符在前；`[^…]` 那种"引用 + 文末定义"
        // 的写法不是 PRT 的脚注语法，写成那样只是一个普通链接）。
        var token = "^[" + text.Trim() + "]";
        var source = Editor.Text;
        int insertAt;

        if (atSourceCaret && IsSourcePaneVisible && Editor.IsKeyboardFocusWithin)
        {
            insertAt = Math.Clamp(Editor.CaretIndex, 0, source.Length);
        }
        else if (block is { Line: > 0 } && block.EndLine > 0)
        {
            var (start, length) = GetLineSpan(source, block.EndLine);
            insertAt = start < 0 ? source.Length : start + length;
        }
        else
        {
            insertAt = source.Length;
        }

        var updated = string.Concat(source.AsSpan(0, insertAt), token, source.AsSpan(insertAt));
        if (!ApplyBatchText(updated, "已插入脚注 " + token + "（一次撤销可回退）"))
        {
            return false;
        }

        return true;
    }

    /// <summary>自检用：等价于在面板里填好正文再点「插入脚注」（不依赖源码栏焦点）。</summary>
    internal bool InsertFootnoteForTest(string text, PrtBlock? block)
        => InsertFootnote(text, block, atSourceCaret: false);
}
