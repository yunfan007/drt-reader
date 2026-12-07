using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 块级插入（P2）：把「插入框」的 42 个片段按**位置四选一**落到块上，而不是只落在源码栏光标处。
//
// 口径：
//   · 位置：上方 / 下方 = 同级（落在块所在容器内）；末尾 = 所在容器末尾（顶层块即文档末尾）；
//     内部 = 该块内部（要求它是容器，否则拒绝并说明）。
//   · 逐行前缀问**映射层**（PrtDocument.Prefixes）——容器内的新行必须带前缀，
//     否则新块会掉出容器结构；引用块里的空行也要带前缀（空行不带前缀会直接结束引用）。
//   · 行内片段（`**` 这类）要有文字选区才有意义：没有选区时**拒绝并说明**（兜底是在源码栏用），
//     绝不在块尾插一对空标记了事。
//   · 一次插入 = 一次选区替换 = 一步撤销。
public partial class DocumentView : UserControl
{
    /// <summary>
    /// 把片段 <paramref name="snippetId"/> 按 <paramref name="position"/> 插到 <paramref name="block"/> 上。
    /// </summary>
    internal bool InsertSnippetAt(PrtBlock block, string snippetId, BlockInsertPosition position, out string reason)
    {
        ArgumentNullException.ThrowIfNull(block);
        reason = string.Empty;

        if (PrtSnippets.ById(snippetId) is not { } snippet)
        {
            reason = Localizer.T("reason.snippet.unknown", snippetId);
            return false;
        }

        if (block.Line <= 0)
        {
            reason = Localizer.T("reason.snippet.noline");
            return false;
        }

        // 行内片段：作用在选中的文字上，不能当成"新块"插。
        if (snippet.Shape == SnippetShape.InlineWrap)
        {
            if (Editor.SelectionLength == 0)
            {
                reason = Localizer.T("reason.snippet.inlinewrap");
                return false;
            }

            ApplySnippet(snippetId);
            return true;
        }

        var newline = PrtSnippets.NewlineOf(Editor.Text);
        var text = snippet.Shape == SnippetShape.LinePrefix
            ? snippet.OpenBlock
            : PrtSnippets.ComposeBlockText(snippet, newline);

        // 下方插入复用既有的整块插入（同一份"落点 + 前缀"实现，不另写一遍）。
        if (position == BlockInsertPosition.Below)
        {
            return InsertAfterBlock(block, text, Localizer.T("status.snippet.below", snippet.Label));
        }

        if (!TryResolveInsertPoint(block, position, out var insertAt, out var prefix, out var needsSeparator, out reason))
        {
            return false;
        }

        // 落点在某段正文之后（不在行首）时先空一行：块与块之间靠空行分界，
        // 少了这一行，新块的围栏会被解析成前一行的续行——整块"消失"进那段话里，且不报任何错。
        var separator = needsSeparator ? SeparatorBeforeBlock(Editor.Text, newline) : string.Empty;
        var inserted = separator + PrefixLines(text, prefix, newline) + newline;
        return ApplyInsertion(insertAt, inserted, Localizer.T("status.snippet.at", DescribePosition(position), snippet.Label));
    }

    /// <summary>按位置算出插入点与逐行前缀（下方插入在调用方就分流了）。</summary>
    private bool TryResolveInsertPoint(
        PrtBlock block,
        BlockInsertPosition position,
        out int insertAt,
        out string prefix,
        out bool needsSeparator,
        out string reason)
    {
        insertAt = 0;
        prefix = string.Empty;
        needsSeparator = false;
        reason = string.Empty;

        if (position == BlockInsertPosition.Above)
        {
            var (lineStart, _) = GetLineSpan(Editor.Text, Math.Max(1, block.Line));
            if (lineStart < 0)
            {
                reason = Localizer.T("reason.snippet.noblockline");
                return false;
            }

            insertAt = lineStart;
            prefix = PrefixOfLine(block.Line);
            return true;
        }

        if (position == BlockInsertPosition.Inside)
        {
            // 列表条目（P3）：子块缩进 = 条目自身缩进 + 2 空格——这正是解析器认作"该条目的续行"的那个深度。
            if (block is ListItemBlock item)
            {
                return TryResolveListItemChildInsert(item, out insertAt, out prefix, out reason);
            }

            if (!IsFencedContainer(block))
            {
                reason = Localizer.T("reason.snippet.notcontainer");
                return false;
            }

            return TryResolveContainerEnd(block, out insertAt, out prefix, out reason);
        }

        // 末尾：所在容器的末尾；顶层块则落在文档末尾。
        if (TryFindParent(block, out var parent) && parent is not null)
        {
            return TryResolveContainerEnd(parent, out insertAt, out prefix, out reason);
        }

        // 顶层块的"末尾"＝文档末尾。落点取正文长度（而不是"最后一行内容之后"），
        // 并把"另起一段"这件事交给 needsSeparator——顶层文档的最后一行**常常是纯文本**，
        // 在那里直接拼新块会与它粘成同一段（前一行的续行），块根本不成形。
        insertAt = Editor.Text.Length;
        needsSeparator = true;
        return true;
    }

    /// <summary>
    /// 新块与「前一段内容」之间的分隔。
    /// <para>
    /// 块与块靠空行分界，所以插入点在某段正文之后时必须先补一个空行；已经有空行就不要再补。
    /// 缺这一行时最安静的表现是"插入没反应"——新块被当成前一行的续行吞进那段话里，不报任何错。
    /// </para>
    /// </summary>
    private static string SeparatorBeforeBlock(string text, string newline)
    {
        if (text.Length == 0 || text.EndsWith(newline + newline, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return text.EndsWith(newline, StringComparison.Ordinal) ? newline : newline + newline;
    }

    /// <summary>
    /// 列表条目内的插入点：接在**该条目消费的最后一行**之后，逐行带"条目缩进 + 2"的前缀。
    /// <para>
    /// 为什么是 +2：解析器把"缩进比条目更深"的行当作该条目的续行、解析成子块（见 <c>ParseList</c>），
    /// 2 空格正是本项目一贯的缩进步长（标准 6.4 宜统一 2 或 4）。条目还没有子块时，
    /// 插入点就是条目行之后，同样落成它的第一个子块。
    /// </para>
    /// </summary>
    private bool TryResolveListItemChildInsert(ListItemBlock item, out int insertAt, out string prefix, out string reason)
    {
        insertAt = 0;
        prefix = string.Empty;
        reason = string.Empty;

        var endLine = Math.Max(item.Line, item.EndLine);
        var (lineStart, lineLength) = GetLineSpan(Editor.Text, endLine);
        if (lineStart < 0)
        {
            reason = Localizer.T("reason.snippet.itemrange");
            return false;
        }

        var indent = PrefixOfLine(item.Line);
        prefix = indent + "  ";

        // 落点取**下一行的行首**而不是"本行行尾"：插入的每一行都要自成一行
        // （行尾插入会把第一个子块挤到条目正文后面，`. 甲  ``` ` 这种）。
        insertAt = SkipNewlines(Editor.Text, lineStart + lineLength);
        return true;
    }

    /// <summary>跳过行尾的换行符，回到"下一行的行首"（已是文末则返回文本长度）。</summary>
    private static int SkipNewlines(string text, int index)
    {
        var cursor = index;
        while (cursor < text.Length && text[cursor] is '\r' or '\n')
        {
            cursor++;
        }

        return cursor;
    }

    /// <summary>容器的插入点：结束围栏行之前（有围栏）或最后一个子块之后（引用这类无围栏容器）。</summary>
    private bool TryResolveContainerEnd(PrtBlock container, out int insertAt, out string prefix, out string reason)
    {
        insertAt = 0;
        prefix = string.Empty;
        reason = string.Empty;

        var text = Editor.Text;
        var endLine = Math.Max(container.Line, container.EndLine);

        // 有结束围栏（`::: end …`）：插到围栏行**之前**，前缀取围栏行自己的前缀
        // （引用里嵌套的围栏块，其前缀是 `> `，新内容也要带）。
        if (endLine > container.Line)
        {
            var (endLineStart, endLineLength) = GetLineSpan(text, endLine);
            if (endLineStart >= 0)
            {
                var endLineText = text.Substring(endLineStart, endLineLength).TrimStart();
                if (endLineText.StartsWith(":::", StringComparison.Ordinal))
                {
                    insertAt = endLineStart;
                    prefix = PrefixOfLine(endLine);
                    return true;
                }
            }
        }

        // 无围栏容器（引用等）：接在最后一行之后，逐行带容器前缀。
        var (lastStart, lastLength) = GetLineSpan(text, endLine);
        if (lastStart < 0)
        {
            reason = Localizer.T("reason.snippet.containend");
            return false;
        }

        prefix = PrefixOfLine(container.Line);
        if (prefix.Length == 0 && container.Column > 1)
        {
            // 容器内却没有逐行前缀记录：宁可不插，也不把新块写到容器外面。
            reason = Localizer.T("reason.snippet.prefix");
            return false;
        }

        insertAt = lastStart + lastLength;
        return true;
    }

    /// <summary>该行在源码里的容器前缀（映射层优先，缺失时退回行首缩进）。</summary>
    private string PrefixOfLine(int line)
    {
        var mapped = Document?.Prefixes.PrefixOf(line) ?? string.Empty;
        if (mapped.Length > 0)
        {
            return mapped;
        }

        var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, line));
        if (lineStart < 0)
        {
            return string.Empty;
        }

        var text = Editor.Text.Substring(lineStart, lineLength);
        var indent = 0;
        while (indent < text.Length && text[indent] == ' ')
        {
            indent++;
        }

        return text[..indent];
    }

    /// <summary>给每一行加前缀（空行也要加：引用里的空行不带前缀会直接结束引用）。</summary>
    private static string PrefixLines(string text, string prefix, string newline)
    {
        if (prefix.Length == 0 || text.Length == 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + (prefix.Length * 4));
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(newline);
            }

            builder.Append(prefix).Append(lines[i]);
        }

        return builder.ToString();
    }

    /// <summary>写入插入文本（一次选区替换 = 一步撤销），随后立即重解析。</summary>
    private bool ApplyInsertion(int insertAt, string inserted, string statusMessage)
    {
        if (insertAt < 0 || insertAt > Editor.Text.Length)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.snippet.badposition"));
            return false;
        }

        Editor.Select(insertAt, 0);
        Editor.SelectedText = inserted;
        ClearBlockSelection(report: false);
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, statusMessage);
        return true;
    }

    private static string DescribePosition(BlockInsertPosition position) => position switch
    {
        BlockInsertPosition.Above => Localizer.T("snippet.position.above"),
        BlockInsertPosition.Below => Localizer.T("snippet.position.below"),
        BlockInsertPosition.End => Localizer.T("snippet.position.end"),
        _ => Localizer.T("snippet.position.inside"),
    };

    /// <summary>
    /// 该块是不是"能装子块的围栏 / 引用容器"。
    /// <para>
    /// 列表**块**不算（往列表里塞一个非条目块没有意义）；列表**条目**走
    /// <see cref="TryResolveListItemChildInsert"/> 那条专用路径（子块缩进 = 条目缩进 + 2）。
    /// </para>
    /// </summary>
    private static bool IsFencedContainer(PrtBlock block)
        => block is SectionBlock or SemanticBlock or SummaryBlock or QuoteBlock or FigureBlock
            or LayoutBlock or ColumnBlock or TabBlock or TextStyleBlock or AlignBlock;

    /// <summary>在块树里找某块的父块（顶层块返回 true 且 parent 为 null）。</summary>
    private bool TryFindParent(PrtBlock target, out PrtBlock? parent)
    {
        parent = null;
        if (Document is not { } document)
        {
            return false;
        }

        foreach (var top in document.Root.Children)
        {
            if (ReferenceEquals(top, target))
            {
                return true;
            }

            if (TryFindParentWithin(top, target, out parent))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryFindParentWithin(PrtBlock current, PrtBlock target, out PrtBlock? parent)
    {
        parent = null;
        foreach (var child in VirtualPreviewBuilder.ChildrenOf(current))
        {
            if (ReferenceEquals(child, target))
            {
                parent = current;
                return true;
            }

            if (TryFindParentWithin(child, target, out parent))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>自检用：等价于在预览菜单里选「插入到…」并点某个片段。</summary>
    internal bool InsertSnippetAtForTest(PrtBlock block, string snippetId, BlockInsertPosition position, out string reason)
        => InsertSnippetAt(block, snippetId, position, out reason);

    // ─────────────────────────────── 菜单装配 ───────────────────────────────

    /// <summary>片段目录的五个分组（目录分组名 → 菜单显示名）。</summary>
    private static readonly (string Group, string Header)[] SnippetMenuGroups =
    [
        (PrtSnippets.GroupBasic, Localizer.T("menu.preview.group.basic")),
        (PrtSnippets.GroupSemantic, Localizer.T("menu.preview.group.semantic")),
        (PrtSnippets.GroupStructure, Localizer.T("menu.preview.group.structure")),
        (PrtSnippets.GroupInline, Localizer.T("menu.preview.group.inline")),
        (PrtSnippets.GroupCompute, Localizer.T("menu.preview.group.compute")),
    ];

    /// <summary>「插入块 → 某个位置」的子菜单：五个分组，每条片段按该落点插入。</summary>
    private MenuItem BuildInsertPositionMenu(string header, BlockInsertPosition position)
    {
        var root = new MenuItem { Header = header };
        foreach (var (group, groupHeader) in SnippetMenuGroups)
        {
            root.Items.Add(BuildInsertPositionGroup(group, groupHeader, position));
        }

        return root;
    }

    private MenuItem BuildInsertPositionGroup(string group, string header, BlockInsertPosition position)
    {
        var root = new MenuItem { Header = header };
        foreach (var snippet in PrtSnippets.InGroup(group))
        {
            var item = new MenuItem { Header = snippet.Label, InputGestureText = snippet.Gesture };
            var id = snippet.Id;
            item.Click += (_, _) => InsertSnippetAtCurrentTarget(id, position);
            root.Items.Add(item);
        }

        return root;
    }

    /// <summary>菜单入口：先解析"以哪一块为基准"（选区优先；多选时拒绝，避免一次插入落到多处）。</summary>
    private void InsertSnippetAtCurrentTarget(string snippetId, BlockInsertPosition position)
    {
        var target = _selectedBlocks.Count switch
        {
            0 => _lastPreviewBlock,
            1 => _selectedBlocks[0],
            _ => null,
        };

        if (target is null)
        {
            StatusMessage?.Invoke(
                this,
                _selectedBlocks.Count > 1
                    ? Localizer.T("status.snippet.multiselect")
                    : Localizer.T("status.snippet.none"));
            return;
        }

        if (!InsertSnippetAt(target, snippetId, position, out var reason))
        {
            ReportWriteRefused(reason);
        }
    }
}
