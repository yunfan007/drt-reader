using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P6（撤销与快捷键统一；§4.8 第 5 行）：**与源码栏逐条对齐**的快捷键，在可视化模式下语义相同、落点按块。
//
// 对照表（左＝源码栏，右＝可视化模式）：两边的入口都收在这里，避免"源码栏有一套、预览另有一套"。
//
//   | 快捷键            | 源码栏                 | 可视化模式                       |
//   |-------------------|------------------------|----------------------------------|
//   | `Ctrl+A`          | 全选文本               | **全选块**（本文件 SelectAllBlocks） |
//   | `Ctrl+L`          | 选中光标所在整行       | **选中光标（或落点）所在块**       |
//   | `Alt+↑` / `Alt+↓` | 光标所在行上移 / 下移  | **整块上移 / 下移**（ApplyBlockMove） |
//   | `F3`              | 继续查找下一处         | 同样继续查找（命中落在预览块上）    |
//   | `Ctrl+F` / `Ctrl+H` | 查找 / 替换          | 同一条查找条（命中全部高亮 + 计数） |
//   | `Ctrl+Z` / `Ctrl+Y` | 撤销 / 重做源码栈    | 同一栈（编辑面内的撤销只在编辑态内） |
//   | `Tab` / `Shift+Tab` | 整行缩进             | **块层级升降**（整块缩进）          |
//   | `Delete`          | 删除选中文本           | **删除选中块**（连同子树）          |
//   | `Ctrl+C/X/V`      | 文本剪贴板             | **块级剪贴板**（落点按目标结构适配） |
//   | `Esc`             | 取消选区 / 编辑        | 取消块选中 / 取消编辑（源码不变）    |
public partial class DocumentView : UserControl
{
    /// <summary>`Ctrl+A`：全选块（可视化模式的"全选"）。</summary>
    internal bool SelectAllBlocks()
    {
        var blocks = FlattenedBlocks();
        if (blocks.Count == 0)
        {
            StatusMessage?.Invoke(this, "文档里没有可选中的块。");
            return false;
        }

        _selectedBlocks.Clear();
        _selectedBlocks.AddRange(blocks);
        _selectionAnchor = blocks[0];
        ReportSelection();
        return true;
    }

    /// <summary>
    /// `Ctrl+L`：选中"当前单元"——源码栏可见时是光标所在整行，否则是**光标（或落点）所在块**。
    /// </summary>
    internal void SelectCurrentUnit()
    {
        if (IsSourcePaneVisible)
        {
            SelectCurrentLine();
            return;
        }

        // 可视化模式：优先用落点块；没有落点则按源码光标所在行反查块。
        var block = _lastPreviewBlock;
        if (block is null && Editor is not null)
        {
            var (line, _) = TextNavigation.ToLineColumn(Editor.Text, Editor.CaretIndex);
            block = FindBlockAtLine(line);
        }

        if (block is null)
        {
            StatusMessage?.Invoke(this, "没有可定位的块：请先在预览里点一下。");
            return;
        }

        SelectBlockAt(block, add: false, range: false);
        if (TryGetContainerForBlock(block, out var container))
        {
            container.BringIntoView();
        }
    }

    /// <summary>
    /// `Alt+↑` / `Alt+↓`：源码栏可见时移动光标所在**行**，否则移动**整块**（可视化模式的语义）。
    /// </summary>
    internal void MoveCurrentUnit(int delta)
    {
        if (IsSourcePaneVisible)
        {
            ApplyLineMove(delta);
            return;
        }

        var block = _lastPreviewBlock;
        if (block is null)
        {
            var selection = OrderedSelection();
            block = selection.Count > 0 ? selection[0] : null;
        }

        if (block is null)
        {
            StatusMessage?.Invoke(this, "没有可移动的块：请先在预览里点一下。");
            return;
        }

        ApplyBlockMove(block, delta);
    }

    /// <summary>`F3`：继续查找下一处（查找条未打开时给出提示）。</summary>
    internal bool FindNextFromShortcut() => FindFromShortcut(forward: true);

    /// <summary>`F3` / `Shift+F3`：按方向继续查找；查找条未打开时给出提示。</summary>
    internal bool FindFromShortcut(bool forward)
    {
        if (!IsFindBarVisible)
        {
            StatusMessage?.Invoke(this, "查找条没打开：按 Ctrl+F 打开查找。");
            return false;
        }

        return FindTo(forward);
    }

    /// <summary>`Ctrl+A`：源码栏可见时全选文本，否则全选块（右键菜单与快捷键共用）。</summary>
    internal void SelectAllUnit()
    {
        if (IsSourcePaneVisible)
        {
            SelectAllText();
            return;
        }

        SelectAllBlocks();
    }

    /// <summary>自检用：等价于按 Ctrl+A（全选块）。</summary>
    internal bool SelectAllBlocksForTest() => SelectAllBlocks();

    /// <summary>自检用：等价于按 Ctrl+L。</summary>
    internal void SelectCurrentUnitForTest() => SelectCurrentUnit();

    /// <summary>自检用：等价于按 Alt+↑ / Alt+↓。</summary>
    internal void MoveCurrentUnitForTest(int delta) => MoveCurrentUnit(delta);
}
