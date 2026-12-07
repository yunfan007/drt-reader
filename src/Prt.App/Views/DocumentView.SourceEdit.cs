using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Rendering;
using Prt.App.Rendering.EditSurface;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 预览内的**就地源码编辑**（DocumentView 的 partial）：可视化模式的"功能对等"通道。
//
// 富文本编辑面（EditSurface）只覆盖能被行内标记安全表达的正文；PRT 里还有大量内容它表达不了——
// 块头参数的任意组合、合并单元格（`++` / `^^`）、表头与对齐分隔行、注释行、无法安全转义的正文、
// 文首 `meta`，以及"一次改一大片结构"。这些在源码栏都能做，若可视化模式做不到，
// 就等于"一编辑就得切模式"——这正是本文件要消除的形态。
//
// 做法：把目标**源码区间原样**放进一个等宽文本框，提交时按"选区替换"写回。
// 它与源码栏是同一种编辑（同一份文本、同一个撤销栈、同样的非法输入后果），
// 因此凡是源码栏能做的编辑，可视化模式都能做——不必切换视图模式。
//
// 三档目标（由粗到细）：
//   · 整篇源码   —— 逃生口，覆盖任意位置的文本手术；
//   · 文首（meta）—— 文档属性、主题、语言、严格模式等；
//   · 单个块     —— 含块头与围栏的整块源码（表格 / 容器 / 任何富文本编辑面不支持的块）。
//
// 与富文本编辑的关系：两者互斥（同一时刻只能有一个编辑态），共用同一套"就地挂载 / 还原 /
// 滚动锁定 / 失焦提交"机制，区别只在提交时的写回方式（结构化投影 vs 原样文本）。
public partial class DocumentView : UserControl
{
    /// <summary>编辑中的源码区间（null = 不在源码编辑态）。区间为 [Start, End) 半开。</summary>
    private (int Start, int End)? _sourceEditSpan;

    /// <summary>源码编辑框（含其外层标签容器时，这里是其中的 TextBox）。</summary>
    private TextBox? _sourceEditBox;

    /// <summary>还原挂载现场（块内替换时换回原元素；浮层时移除外层容器）。</summary>
    private Action? _sourceEditRestore;

    /// <summary>正在编辑的目标描述（状态栏与自检用）。</summary>
    private string _sourceEditLabel = string.Empty;

    /// <summary>是否处于就地源码编辑态（自检与守卫用）。</summary>
    internal bool IsSourceEditing => _sourceEditSpan is not null;

    /// <summary>正在编辑的目标描述（自检用）。</summary>
    internal string SourceEditLabel => _sourceEditLabel;

    /// <summary>源码编辑框当前文本（自检驱动用；正常交互直接在框里打字）。</summary>
    internal string SourceEditText
    {
        get => _sourceEditBox?.Text ?? string.Empty;
        set
        {
            if (_sourceEditBox is not null)
            {
                _sourceEditBox.Text = value;
            }
        }
    }

    /// <summary>
    /// 是否已有就地编辑态在进行（富文本 / 单元格 / 空文档 / 源码）。
    /// <para>
    /// 各处鼠标守卫统一用这一条判断：编辑态期间再点预览，不应被拉进第二种编辑态
    /// （那会让两个编辑面互相踩踏）。新增编辑态时**只改这一处**。
    /// </para>
    /// </summary>
    private bool IsEditingInPlace => _editBlock is not null || _sourceEditSpan is not null;

    // ───────────────────────────── 进入源码编辑 ─────────────────────────────

    /// <summary>就地编辑**该块的整段源码**（含块头行与结束围栏；不切换视图模式）。</summary>
    /// <param name="label">状态栏与提示里显示的目标描述；null 时按块类型生成。</param>
    internal bool BeginBlockSourceEdit(PrtBlock block, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(block);

        if (!TryGetBlockSourceSpan(block, out var start, out var end))
        {
            StatusMessage?.Invoke(this, "无法定位该块的源码区间，请在源码栏修改。");
            return false;
        }

        return BeginSourceEdit(
            start,
            end,
            label ?? ("整块源码：" + block.GetType().Name.Replace("Block", string.Empty, StringComparison.Ordinal)),
            block);
    }

    /// <summary>就地编辑**文档属性 / 文首源码**：优先改文首的 meta 块，其次改文首文本区。</summary>
    internal bool BeginHeadSourceEdit()
    {
        if (Document?.Root.Children.OfType<MetaBlock>().FirstOrDefault() is { } meta)
        {
            return BeginBlockSourceEdit(meta, "文档属性（meta 块）");
        }

        if (!TryGetHeadSourceSpan(out var start, out var end))
        {
            StatusMessage?.Invoke(this,
                "文首没有可编辑的源码（文档属性写在文首的 `::: meta` 块里），请改用「编辑整篇源码」。");
            return false;
        }

        return BeginSourceEdit(start, end, "文首源码（meta / 文档属性）", block: null);
    }

    /// <summary>就地编辑**整篇源码**（逃生口）：任意位置、任意结构的文本手术。</summary>
    internal bool BeginWholeDocumentSourceEdit()
    {
        var text = Editor.Text;
        return BeginSourceEdit(0, text.Length, "整篇源码（逃生口）", block: null);
    }

    /// <summary>把该块的源码整段包进一个片段（语义框 / 结构块 / 折叠 / 分栏…）。</summary>
    /// <remarks>与源码栏的「插入框」是同一条管线：把选区设成该块，再走包裹逻辑。</remarks>
    internal bool WrapBlockInSnippet(PrtBlock block, string snippetId)
    {
        ArgumentNullException.ThrowIfNull(block);

        if (!TryGetBlockSourceSpan(block, out var start, out var end))
        {
            StatusMessage?.Invoke(this, "无法定位该块的源码区间，请在源码栏修改。");
            return false;
        }

        Editor.Select(start, end - start);
        ApplySnippet(snippetId);

        // 可视化模式下这是离散动作：立刻重排一次，不等防抖。
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, "已把该块包进新容器");
        return true;
    }

    /// <summary>该块的完整源码区间：[块首行行首, 块内容末尾)（含块头与结束围栏，不含尾随换行）。</summary>
    private bool TryGetBlockSourceSpan(PrtBlock block, out int start, out int end)
    {
        start = 0;
        end = 0;

        if (Document is null || block.Line <= 0)
        {
            return false;
        }

        var (lineStart, _) = GetLineSpan(Editor.Text, block.Line);
        if (lineStart < 0)
        {
            return false;
        }

        // 结束位置用解析器回填的 EndLine（精确到"本块消费到哪一行"），
        // 而不是"下一个块的行首"——后者会把块间空行、乃至容器结束围栏一并吞掉。
        var contentEnd = GetBlockContentEnd(Editor.Text, block);
        if (contentEnd <= lineStart)
        {
            return false;
        }

        start = lineStart;
        end = contentEnd;
        return true;
    }

    /// <summary>文首区间：[0, 首个可锚定块的行首)；没有块时退化为整篇。</summary>
    private bool TryGetHeadSourceSpan(out int start, out int end)
    {
        start = 0;
        end = 0;

        var text = Editor.Text;
        if (text.Length == 0)
        {
            return false;
        }

        var firstLine = int.MaxValue;
        foreach (var block in _anchorIndex.Keys)
        {
            if (block.Line > 0 && block.Line < firstLine)
            {
                firstLine = block.Line;
            }
        }

        if (firstLine == int.MaxValue)
        {
            end = text.Length;      // 没有任何可锚定块：文首即整篇
            return true;
        }

        var (lineStart, _) = GetLineSpan(text, firstLine);
        if (lineStart <= 0)
        {
            return false;           // 第一个块就在文首：没有独立的文首可编辑
        }

        // 去掉文首与首个块之间的空行（它们属于分隔，不属于文首内容）。
        end = lineStart;
        while (end > 0 && (text[end - 1] == '\n' || text[end - 1] == '\r'))
        {
            end--;
        }

        return end > 0;
    }

    /// <summary>建立源码编辑态：造框、挂载（块内替换 / 预览区浮层）、锁定滚动、取焦点。</summary>
    private bool BeginSourceEdit(int start, int end, string label, PrtBlock? block)
    {
        if (IsEditingInPlace || Document is null)
        {
            return false;
        }

        if (start < 0 || end < start || end > Editor.Text.Length)
        {
            return false;
        }

        var box = CreateSourceEditBox(start, end);
        var root = BuildSourceEditRoot(label, box);

        // 挂载点优先取该块在预览里的呈现元素；取不到（章节头 / meta / refs 这类没有独立元素的块，
        // 或所在区域尚未展开）就退化为预览区顶部的浮层——源码编辑**不得**因为没有渲染元素而不可用。
        Action? restore = block is not null ? TryMountInBlock(block, root) : null;

        if (restore is null)
        {
            var host = PreviewHost;
            root.VerticalAlignment = VerticalAlignment.Top;
            root.HorizontalAlignment = HorizontalAlignment.Stretch;
            root.Margin = new Thickness(12);
            host.Children.Add(root);
            restore = () => host.Children.Remove(root);
        }

        _sourceEditSpan = (start, end);
        _sourceEditBox = box;
        _sourceEditRestore = restore;
        _sourceEditLabel = label;

        Preview.SetScrollLocked(true);
        box.Focus();
        box.CaretIndex = 0;
        StatusMessage?.Invoke(this, "已进入源码编辑（不切换视图模式）：" + label + "；Ctrl+Enter 提交，Esc 取消");
        return true;
    }

    /// <summary>把源码编辑层就地挂到该块的呈现元素上；挂不上返回 null（由调用方改用浮层）。</summary>
    private Action? TryMountInBlock(PrtBlock block, FrameworkElement root)
    {
        if (!TryResolveEditHost(block, out var container, out var targetElement))
        {
            return null;
        }

        // 与富文本编辑同一套判定：块本身就是整项内容时替换整项，否则只替换它自己的那个元素。
        var blockIsTheItem = targetElement is not null && ReferenceEquals(container.Content, targetElement);
        if (blockIsTheItem)
        {
            var hostContainer = container;
            hostContainer.Content = root;
            return () => hostContainer.Content = null;
        }

        if (targetElement is null || !EditSurfaceHost.TryReplace(targetElement, root, out var restore))
        {
            return null;
        }

        return restore;
    }

    /// <summary>造源码编辑框：等宽、原样文本、自带提示与按键语义。</summary>
    private TextBox CreateSourceEditBox(int start, int end)
    {
        var box = new TextBox
        {
            Text = Editor.Text.Substring(start, end - start),
            AcceptsReturn = true,
            AcceptsTab = true,
            FontFamily = Editor.FontFamily,          // 源码就该是等宽的
            FontSize = 13d,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = TryFindResource("App.PanelBg") as Brush ?? Brushes.White,
            Foreground = TryFindResource("App.Text") as Brush ?? Brushes.Black,
            BorderBrush = SyncHighlightBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            MinWidth = 320,
            MaxHeight = Math.Max(160, (_previewScroll?.ViewportHeight ?? 600) - 96),
        };

        box.PreviewKeyDown += OnSourceEditKeyDown;
        box.LostKeyboardFocus += OnSourceEditLostFocus;
        return box;
    }

    /// <summary>编辑框外层：顶部一行提示 + 源码框（让用户始终知道自己在改哪一段）。</summary>
    private FrameworkElement BuildSourceEditRoot(string label, TextBox box)
    {
        // P7（一致性收尾）：就地源码小窗的提示写全三件事——**在改哪一段**、**怎么提交/取消**、
        // **改完会怎样**（不切模式、一次提交 = 一步撤销）。窗口太小、只能靠提示说清楚。
        var hint = new TextBlock
        {
            Text = "源码编辑（" + label + "）：直接改下面的源码即可。"
                   + "Ctrl+Enter 提交、Esc 取消；提交后立即重排预览（不切换视图模式），整段替换算一步撤销。"
                   + "不想手改时按 Esc 原样退出即可，源码一字不动。",
            Foreground = TryFindResource("App.SubtleText") as Brush ?? Brushes.Gray,
            FontSize = 11d,
            Margin = new Thickness(2, 0, 2, 4),
            TextWrapping = TextWrapping.Wrap,
        };

        var panel = new StackPanel();
        panel.Children.Add(hint);
        panel.Children.Add(box);

        return new Border
        {
            Background = TryFindResource("App.PanelBg") as Brush ?? Brushes.White,
            BorderBrush = SyncHighlightBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            Child = panel,
        };
    }

    // ───────────────────────────── 提交 / 取消 ─────────────────────────────

    /// <summary>
    /// 提交源码编辑：把框里的文本**原样**替换回该区间（选区替换，保留撤销栈 → 一次提交 = 一步撤销），
    /// 随后立即重新解析渲染。
    /// </summary>
    /// <remarks>
    /// 这里刻意**不做**行内标记投影与回读自检：这是"源码编辑"，用户看到的就是源码，
    /// 后果与在源码栏直接改字一致（可能写出非法语法 → 诊断面板如实报错）。
    /// 富文本编辑面那条路径仍然保留它自己的严格写回自检。
    /// </remarks>
    internal void CommitSourceEdit()
    {
        if (_sourceEditSpan is not { } span || _sourceEditBox is null)
        {
            return;
        }

        var text = _sourceEditBox.Text;
        EndSourceEditUi();

        Editor.Select(span.Start, span.End - span.Start);
        Editor.SelectedText = NormalizeNewlines(text);

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, "源码编辑已提交");
    }

    /// <summary>取消源码编辑：源码不动，恢复原有渲染。</summary>
    internal void CancelSourceEdit()
    {
        if (!IsSourceEditing)
        {
            return;
        }

        EndSourceEditUi();
        Reparse();
        StatusMessage?.Invoke(this, "已取消源码编辑");
    }

    /// <summary>拆除源码编辑态的界面痕迹（解锁滚动、还原挂载），字段全部复位。</summary>
    private void EndSourceEditUi()
    {
        Preview.SetScrollLocked(false);

        if (_sourceEditBox is not null)
        {
            _sourceEditBox.PreviewKeyDown -= OnSourceEditKeyDown;
            _sourceEditBox.LostKeyboardFocus -= OnSourceEditLostFocus;
        }

        _sourceEditRestore?.Invoke();
        _sourceEditRestore = null;
        _sourceEditBox = null;
        _sourceEditSpan = null;
        _sourceEditLabel = string.Empty;
    }

    /// <summary>源码编辑框内按键：Ctrl+Enter 提交；Esc 取消（与富文本编辑面同一套语义）。</summary>
    private void OnSourceEditKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelSourceEdit();
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            CommitSourceEdit();
        }
    }

    /// <summary>失焦即提交（与富文本编辑面一致；右键菜单抢焦点不算）。</summary>
    private void OnSourceEditLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (FocusMovedToContextMenu(e))
        {
            return;
        }

        CommitSourceEdit();
    }

    // ───────────────────────────── 块级插入 / 包裹（源码级，与源码栏同一管线） ─────────────────────────────

    /// <summary>
    /// 「包裹此块进…」子菜单：与源码栏「插入框」共用 <see cref="PrtSnippets"/> 与包裹逻辑，
    /// 因此两边能做的事完全一致（源码栏包选区、可视化包该块）。
    /// </summary>
    private MenuItem BuildWrapBlockGroup(string group, string header)
    {
        var root = new MenuItem { Header = header };
        foreach (var snippet in PrtSnippets.InGroup(group))
        {
            var item = new MenuItem
            {
                Header = snippet.Label,
                InputGestureText = snippet.Gesture,
            };
            var id = snippet.Id;
            item.Click += (_, _) =>
            {
                // 有块选区就包裹整个选区（§4.5 第 1 行），否则包裹落点那一块；
                // 白名单之外的类型（插图 / 公式 / 表格 / 计算块）一律拒绝并说明代价。
                if (WrapSelectionInSnippet(id, out var wrapReason))
                {
                    return;
                }

                if (_lastPreviewBlock is { } block && TryWrapBlockInSnippet(block, id, out wrapReason))
                {
                    return;
                }

                ReportWriteRefused(wrapReason);
            };
            root.Items.Add(item);
        }

        return root;
    }

    /// <summary>在最后点击的块**上方**插入一个空段落（源码级插入），并把光标落在新行。</summary>
    private void InsertParagraphBeforeCurrentBlock()
    {
        var block = _lastPreviewBlock;
        if (block is null || block.Line <= 0)
        {
            StatusMessage?.Invoke(this, "请先在预览中点击要操作的位置。");
            return;
        }

        var (insertAt, _) = GetLineSpan(Editor.Text, block.Line);
        if (insertAt < 0)
        {
            StatusMessage?.Invoke(this, "无法定位该块所在的源码行");
            return;
        }

        var newline = Editor.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var inserted = "新段落" + newline + newline;

        Editor.Select(insertAt, 0);
        Editor.SelectedText = inserted;
        Editor.Select(insertAt, "新段落".Length);
        FocusEditor();

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, "已在上方插入段落");
    }
}
