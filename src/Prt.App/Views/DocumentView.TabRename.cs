using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P4（§4.5 第 2 行）：标签页名**就地双击改名**。
//
// 做法：双击页签头 → 把 TabItem.Header 从 TextBlock 换成 TextBox（就地，不弹窗）→
// Enter / 失焦提交、Esc 取消 → 写回 `name="…"` 参数 → 重新解析渲染。
// 只改块头参数，页签内容一字不动；写回走与属性面板同一条路（BlockHeaderWriter + 一次撤销）。
public partial class DocumentView : UserControl
{
    private TextBox? _tabRenameBox;
    private TabBlock? _tabRenameTarget;

    /// <summary>页签头被双击：就地换成输入框。</summary>
    private void BeginTabRename(TabBlock tab, TabItem tabItem)
    {
        CancelTabRename();

        var current = tab.Name ?? string.Empty;
        var box = new TextBox
        {
            Text = current,
            MinWidth = 90,
            Padding = new Thickness(4, 1, 4, 1),
            VerticalAlignment = VerticalAlignment.Center,
        };

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitTabRename();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelTabRename();
                e.Handled = true;
            }
        };

        box.LostKeyboardFocus += (_, _) => CommitTabRename();

        _tabRenameBox = box;
        _tabRenameTarget = tab;
        tabItem.Header = box;
        box.Focus();
        box.SelectAll();
    }

    /// <summary>提交页签改名（Enter / 失焦）：写回 `name=` 后重排预览。</summary>
    private void CommitTabRename()
    {
        var box = _tabRenameBox;
        var tab = _tabRenameTarget;
        _tabRenameBox = null;
        _tabRenameTarget = null;

        if (box is null || tab is null)
        {
            return;
        }

        var name = box.Text.Trim();
        if (string.Equals(name, tab.Name ?? string.Empty, StringComparison.Ordinal))
        {
            Reparse();
            return;
        }

        if (name.Length == 0)
        {
            StatusMessage?.Invoke(this, "页签名不能为空：请填一个名字（Esc 可取消）。");
            Reparse();
            return;
        }

        if (!ApplyBlockProperties(tab, [new HeaderUpdate("name", name)], freeText: null))
        {
            Reparse();
            return;
        }

        StatusMessage?.Invoke(this, "页签名已改为「" + name + "」（一次撤销可回退）");
        Reparse();
    }

    /// <summary>取消改名（Esc）：重新渲染即可恢复原页签头。</summary>
    private void CancelTabRename()
    {
        if (_tabRenameBox is null)
        {
            return;
        }

        _tabRenameBox = null;
        _tabRenameTarget = null;
        Reparse();
    }

    /// <summary>自检用：等价于双击页签头、输入新名字后回车。</summary>
    internal bool RenameTabForTest(PrtBlock? block, string name)
    {
        if (block is not TabBlock tab)
        {
            StatusMessage?.Invoke(this, "该块不是标签页（tab）块。");
            return false;
        }

        return ApplyBlockProperties(tab, [new HeaderUpdate("name", name)], freeText: null);
    }
}
