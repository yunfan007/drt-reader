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
    private bool TryCommitVerbatimWithSwitchedFence(
        PrtBlock block,
        VerbatimBody body,
        string content,
        out string reason)
    {
        reason = string.Empty;
        var newMarker = body.Marker == '`' ? '~' : '`';
        var newFence = new string(newMarker, 3);
        var oldFence = new string(body.Marker, 3);

        var hasBacktickLines = false;
        var hasTildeLines = false;
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length >= 3 && trimmed[0] == '`' && trimmed[1] == '`' && trimmed[2] == '`')
            {
                hasBacktickLines = true;
            }

            if (trimmed.Length >= 3 && trimmed[0] == '~' && trimmed[1] == '~' && trimmed[2] == '~')
            {
                hasTildeLines = true;
            }
        }

        if (hasBacktickLines && hasTildeLines)
        {
            reason = Localizer.T("reason.preview.fenceconflict");
            return false;
        }

        if (newMarker == '`' ? hasBacktickLines : hasTildeLines)
        {
            reason = Localizer.T("reason.preview.fencemarkerused");
            return false;
        }

        var text = Editor.Text;
        var (openerStart, openerLength) = GetLineSpan(text, body.OpenerLine);
        if (openerStart < 0)
        {
            reason = Localizer.T("reason.preview.fencenolocate");
            return false;
        }

        var prefix = Document?.Prefixes.PrefixOf(body.OpenerLine) ?? string.Empty;
        var openerText = text.Substring(openerStart, openerLength);
        var openerBody = openerText.TrimStart();
        var suffix = openerBody.StartsWith(oldFence, StringComparison.Ordinal)
            ? openerBody[3..]          // 保留语言标记 / 参数（如 ```csharp 的 "csharp"）
            : string.Empty;

        var rebuilt = new StringBuilder();
        rebuilt.Append(prefix).Append(newFence).Append(suffix).Append('\n');
        foreach (var line in content.Split('\n'))
        {
            rebuilt.Append(prefix).Append(line).Append('\n');
        }

        rebuilt.Append(prefix).Append(newFence);

        // 替换范围：首行围栏行首 → 结束围栏行尾（未闭合时到文末），一次选区替换 = 一步撤销。
        var replaceEnd = text.Length;
        if (body.CloserLine > 0)
        {
            var (closerStart, closerLength) = GetLineSpan(text, body.CloserLine);
            if (closerStart >= 0)
            {
                replaceEnd = closerStart + closerLength;
            }
        }

        EndInPlaceEditUi();

        Editor.Select(openerStart, replaceEnd - openerStart);
        Editor.SelectedText = NormalizeNewlines(rebuilt.ToString());

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.fencechanged", newFence.ToString()));
        return true;
    }

    /// <summary>校验逐字内容不会提前结束所在围栏。</summary>
    private static bool TryValidateVerbatimContent(string content, VerbatimBody body, out string reason)
    {
        reason = string.Empty;
        if (content.Length == 0)
        {
            return true;
        }

        foreach (var line in content.Split('\n'))
        {
            if (!IsCloserLine(line, body.IsBacktickFence, body.Marker))
            {
                continue;
            }

            reason = body.IsBacktickFence
                ? Localizer.T("reason.preview.fenceline", body.Marker.ToString())
                : Localizer.T("reason.preview.closerline");
            return false;
        }

        return true;
    }

    /// <summary>统计文本行数（与 <see cref="GetLineSpan"/> 的行号口径一致）。</summary>
    private static int CountLines(string text)
    {
        var count = 1;
        foreach (var c in text)
        {
            if (c == '\n')
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 跳过列表标记，返回正文起始下标。
    /// <para>
    /// 与 <c>BlockParser.ParseList</c> 的取法一致：先跳无序标记（<c>-</c>/<c>*</c>/<c>+</c>）
    /// 或有序标记（<c>数字.</c>），再跳空白，最后跳任务清单标记（<c>[ ]</c>/<c>[x]</c>）。
    /// </para>
    /// </summary>
    private static int SkipListMarker(string line, int from)
    {
        var index = from;

        if (index < line.Length && (line[index] == '-' || line[index] == '*' || line[index] == '+'))
        {
            index++;
        }
        else
        {
            while (index < line.Length && char.IsAsciiDigit(line[index]))
            {
                index++;
            }

            if (index < line.Length && line[index] == '.')
            {
                index++;
            }
        }

        while (index < line.Length && line[index] == ' ')
        {
            index++;
        }

        if (index + 2 < line.Length && line[index] == '[' && line[index + 2] == ']')
        {
            index += 3;
            while (index < line.Length && line[index] == ' ')
            {
                index++;
            }
        }

        return index;
    }

    /// <summary>把标记文本里的 `\n` 统一为文档实际使用的换行（CRLF 文档不产生混行尾）。</summary>
    private string NormalizeNewlines(string markup)
        => Editor.Text.Contains("\r\n", StringComparison.Ordinal)
            ? markup.Replace("\n", "\r\n", StringComparison.Ordinal)
            : markup;

    /// <summary>
    /// 双击预览中的块 → 可视化编辑（单击仍是「点击定位源码」，两者不冲突）。
    /// <para>
    /// 走<strong>隧道</strong>的 <c>PreviewMouseDown</c>：列表项容器会在冒泡阶段把
    /// <c>MouseLeftButtonDown</c> 标记为已处理，导致 <c>MouseDoubleClick</c> 永不触发。
    /// 隧道阶段自根向下，ListBox 先于列表项收到；这里只在左键第二次按下时进入编辑，
    /// 并吃掉事件阻止列表项做选中处理。
    /// 落在表格单元格上时优先进入<strong>单元格</strong>编辑；否则按块编辑。
    /// </para>
    /// </summary>
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2 || IsEditingInPlace)
        {
            return;
        }

        if (TryBeginEditAt(e.OriginalSource as DependencyObject ?? Preview))
        {
            // 已进入编辑态：吃掉这次点击，别再让列表项去做选中处理。
            e.Handled = true;
        }
    }

    /// <summary>
    /// 按落点进入可视化编辑：先试**单元格**（表格格子的编辑目标是「块 + 行列」），再按块。
    /// <para>与鼠标事件分离，便于单独验证「落点 → 编辑」的分派（自检用）。</para>
    /// </summary>
    internal bool TryBeginEditAt(DependencyObject source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (IsEditingInPlace)
        {
            return false;
        }

        // 空文档占位：命中「可双击首段」占位行则进入空文档首段编辑。
        // 真实鼠标落点是文本内部的 Run（TextElement，非 Visual），不能向下做视觉查找；
        // 沿 parent 向上找挂 HintTag 的框架元素（与块命中定位同源）。
        if (_emptySession is null
            && FindHintAncestor(source) is { } hint)
        {
            return BeginEmptyDocumentEdit(hint);
        }

        if (Preview.TryGetCellAt(source, out var cell) && BeginCellEdit(cell))
        {
            return true;
        }

        return Preview.TryGetBlockAt(source, out var block) && BeginInPlaceEdit(block);
    }

    /// <summary>
    /// 进入新的编辑目标前，处理「上一处还在编辑态」这件事。
    /// <para>
    /// 写回被拒时本工具有意**留在编辑态**（让用户就地修正内容），代价是 <c>IsEditingInPlace</c> 长期为真。
    /// 若此时一律拒绝新落点，用户就再也改不了别的块 / 格——唯一出路是按 Esc，而状态栏那句
    /// 「按 Esc 放弃」读起来更像"这一处就这样了"，于是现象就是「改完一行，别的行怎么点都进不去」。
    /// 这里的口径：
    /// </para>
    /// <list type="bullet">
    ///   <item>落点与当前编辑目标**同一处** → 交给原编辑面继续改（写回被拒本来就要求用户接着改它）；</item>
    ///   <item>落点**不同** → 先把上一处按 Esc 的口径放弃（源码一个字不动——它本来就没写回成功），
    ///         再进入新落点，并如实告诉用户上一处被放弃了。</item>
    /// </list>
    /// <para>
    /// 用 <see cref="EndInPlaceEditUi"/> 而不是 <see cref="CancelInPlaceEdit"/>：后者会触发一次重新解析，
    /// <c>IsParseInProgress</c> 一立起来，紧随其后的进入动作又会被挡回去——那正是要修的那个现象。
    /// 这里源码本来就没被改动过，不必重解析，把编辑面换回渲染内容即可。
    /// </para>
    /// </summary>
    /// <returns>可以继续进入新落点返回 <see langword="true"/>；应让原编辑面继续用返回 <see langword="false"/>。</returns>
    private bool ShouldYieldCurrentEdit(PrtBlock block, TableCellTarget? cell)
    {
        if (!IsEditingInPlace)
        {
            return true;
        }

        var same = cell is not null
            ? _editCell is not null
              && ReferenceEquals(_editCell.TableBlock, cell.TableBlock)
              && _editCell.RowIndex == cell.RowIndex
              && _editCell.CellIndex == cell.CellIndex
            : _editCell is null && ReferenceEquals(_editBlock, block);

        if (same)
        {
            return false;
        }

        EndInPlaceEditUi();
        StatusMessage?.Invoke(this, Localizer.T("status.preview.editmoved"));
        return true;
    }

    /// <summary>当前文档是否为 Markdown 格式。MD 文件的可视化编辑只提供 MD 合法的子集功能。</summary>
    private bool IsMarkdown => Tab.FileFormat == DocumentFileFormat.Markdown;

    /// <summary>
    /// 预览（可视化模式）右键菜单。
    /// <para>
    /// 与源码栏旧菜单同源：撤销 / 重做 / 剪切 / 复制 / 粘贴、选中当前行块、
    /// 「这一行（可视编辑）」（把落点块换成标题 / 列表 / 引用 / 代码 / 普通段落，或整块上下移、
    /// 提高 / 降低层级）与「插入框」（语义框 13 种 / 结构块 8 种 / 基础块 7 种，与源码栏同一份
    /// <see cref="PrtSnippets"/> 目录）。可视化模式无需切回源码栏即可完成这些源码级改写；
    /// 操作写回同一份源码、触发同一次重解析，保留撤销栈。
    /// </para>
    /// <para>
    /// Markdown 文档只提供 MD 合法的子集：语义框与结构块（PRT 专有的 ::: 围栏语法）不出现在
    /// 「插入框」中；缩进 / 反缩进（Tab / Shift+Tab）属于 PRT 层级变更，MD 中不适用，故禁用。
    /// </para>
    /// </summary>
    private void BuildPreviewContextMenu()
    {
        var menu = new ContextMenu();

        // ───── 文本编辑五项：撤销 / 重做 / 剪切 / 复制 / 粘贴 ─────
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.undo"), "Ctrl+Z", () => Undo()));
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.redo"), "Ctrl+Y", () => Redo()));
        menu.Items.Add(new Separator());

        _previewCutItem = CreateCommandItem(Localizer.T("menu.edit.cut"), "Ctrl+X", () => Cut());
        _previewCopyItem = CreateCommandItem(Localizer.T("menu.edit.copy"), "Ctrl+C", () => Copy());
        _previewPasteItem = CreateCommandItem(Localizer.T("menu.edit.paste"), "Ctrl+V", () => Paste());
        menu.Items.Add(_previewCutItem);
        menu.Items.Add(_previewCopyItem);
        menu.Items.Add(_previewPasteItem);

        menu.Items.Add(new Separator());

        // 选中当前“行块”（可视化模式下即落点所在的块；源码栏可见时才是源码整行）。
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.selectline"), "Ctrl+L", () => SelectCurrentUnit()));
        menu.Items.Add(new Separator());

        // ───── 「这一行（可视编辑）」：改块角色 / 移动 / 变层级 ─────
        var lineMenu = new MenuItem { Header = Localizer.T("menu.line.visual") };
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading1"), LineKind.Heading1));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading2"), LineKind.Heading2));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading3"), LineKind.Heading3));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading4"), LineKind.Heading4));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading5"), LineKind.Heading5));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.heading6"), LineKind.Heading6));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.bullet"), LineKind.Bullet));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.ordered"), LineKind.Ordered));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.task"), LineKind.Task));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.quote"), LineKind.Quote));
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.code"), LineKind.Code));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateBlockRoleItem(Localizer.T("menu.kind.plain.strip"), LineKind.Plain));
        lineMenu.Items.Add(new Separator());
        lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.moveup"), "Alt+↑", () => MoveCurrentUnit(-1)));
        lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.movedown"), "Alt+↓", () => MoveCurrentUnit(+1)));
        // Markdown 不使用 PRT 的缩进 / 反缩进层级变更，MD 文件下禁用。
        if (!IsMarkdown)
        {
            lineMenu.Items.Add(new Separator());
            lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.indent"), "Tab", () => IndentCurrentBlock(deeper: true)));
            lineMenu.Items.Add(CreateCommandItem(Localizer.T("menu.line.outdent"), "Shift+Tab", () => IndentCurrentBlock(deeper: false)));
        }
        menu.Items.Add(lineMenu);

        menu.Items.Add(new Separator());
        _mergeSelectionItem = CreateCommandItem(Localizer.T("menu.merge.selection"), string.Empty, () => MergeSelectedBlocks());
        menu.Items.Add(_mergeSelectionItem);

        menu.Items.Add(new Separator());

        // ───── 「插入框」：与源码栏同一份片段目录 ─────
        _insertMenu = new MenuItem { Header = Localizer.T("menu.insertbox") };
        // Markdown 只提供 MD 合法的子集：基础块。语义框与结构块是 PRT 专有的 ::: 围栏语法，
        // 在 MD 文档中不可用，故不出现在「插入框」中。
        if (!IsMarkdown)
        {
            _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupSemantic, Localizer.T("menu.preview.group.semantic")));
            _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupStructure, Localizer.T("menu.preview.group.structure")));
        }
        _insertMenu.Items.Add(BuildSnippetGroup(PrtSnippets.GroupBasic, Localizer.T("menu.preview.group.basic")));
        menu.Items.Add(_insertMenu);

        _wrapHintItem = new MenuItem
        {
            Header = Localizer.T("menu.insertbox.hint"),
            IsEnabled = false,
        };
        menu.Items.Add(new Separator());
        menu.Items.Add(_wrapHintItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateCommandItem(Localizer.T("menu.edit.selectall"), "Ctrl+A", () => SelectAllUnit()));

        menu.Opened += OnPreviewContextMenuOpened;
        _previewContextMenu = menu;
    }

    /// <summary>预览右键菜单打开时按当前选区与落点刷新各项可用性。</summary>
    private void OnPreviewContextMenuOpened(object sender, RoutedEventArgs e)
    {
        var hasSelection = Editor.SelectionLength > 0;

        if (_previewCutItem is not null)
        {
            _previewCutItem.IsEnabled = hasSelection;
        }
        if (_previewCopyItem is not null)
        {
            _previewCopyItem.IsEnabled = hasSelection;
        }
        if (_previewPasteItem is not null)
        {
            // 粘贴恒可用：剪贴板无文本时 Paste() 安静地不做（见 DocumentView.Paste）。
            _previewPasteItem.IsEnabled = true;
        }

        if (_mergeSelectionItem is not null)
        {
            _mergeSelectionItem.IsEnabled = SelectedBlockCount >= 2;
        }

        if (_insertMenu is not null)
        {
            _insertMenu.Header = hasSelection
                ? Localizer.T("menu.insertbox.wrap")
                : Localizer.T("menu.insertbox.skeleton");
        }
        if (_wrapHintItem is not null)
        {
            _wrapHintItem.Header = hasSelection
                ? Localizer.T("status.menus.wrapwhat")
                : Localizer.T("status.menus.skeletonwhat");
        }
    }

    /// <summary>「这一行（可视编辑）」下的单项：把落点块改写为指定形态。</summary>
    private MenuItem CreateBlockRoleItem(string label, LineKind kind)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) =>
        {
            if (_lastPreviewBlock is { } block)
            {
                ApplyBlockKind(block, kind);
            }
            else
            {
                StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
            }
        };
        return item;
    }

    /// <summary>提高 / 降低落点块的层级（列表嵌套 / 容器内整体右移）。</summary>
    private void IndentCurrentBlock(bool deeper)
    {
        if (_lastPreviewBlock is { } block)
        {
            // IndentBlock 自行给出"已是最内 / 最外层"或"无法定位块"的提示，这里不再重复发声。
            IndentBlock(block, deeper: deeper);
        }
        else
        {
            StatusMessage?.Invoke(this, Localizer.T("status.convert.clickblock"));
        }
    }

    /// <summary>
    /// 在最后点击的块**之后**插入一个空段落（源码级插入）。
    /// <para>
    /// 落点由 <see cref="InsertAfterBlock"/> 按"本块内容末尾"决定：块在容器内时新段落落在容器内，
    /// 不会像过去那样因为取"下一个块的行首"而掉到容器外面。
    /// </para>
    /// </summary>
    private void InsertParagraphAfterCurrentBlock()
    {
        var block = _lastPreviewBlock;
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.clicktarget"));
            return;
        }

        InsertAfterBlock(block, Localizer.T("status.preview.newparagraph"), Localizer.T("status.preview.paragraphinserted"));
    }

    /// <summary>
    /// 删除最后点击的块。
    /// <para>
    /// 走 <see cref="DeleteBlock"/> 的统一区间口径：范围由块自己的 EndLine 决定，
    /// 因此删章节 / 容器时**整棵子树一并删除**（旧实现取"下一个锚点行首"，会把子树留在原地）。
    /// </para>
    /// </summary>
    private void DeleteCurrentBlock()
    {
        var block = _lastPreviewBlock;
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.preview.clicktarget"));
            return;
        }

        DeleteBlock(block, Localizer.T("status.preview.blockdeleted"));
    }
}
