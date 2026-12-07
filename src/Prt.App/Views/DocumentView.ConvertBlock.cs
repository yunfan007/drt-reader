using System.Windows.Controls;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P2 余项（⑥ 完整类型转换菜单）：块级"改形态"的三条腿——
//   · 行级形态（段落 / 标题 1–6 / 列表 / 任务 / 引用 / 代码）走 LineEdit，菜单早已全覆盖（`此块（可视编辑）`）；
//   · 容器化（包进语义框 / 摘要 / 章节 / 折叠 / 标签页 / 分栏）走 WrapBlockInSnippet；
//   · 本文件补上缺的两处：**转为目录指令**、**解开容器**，并给"包裹"加一道**白名单**——
//     插图 / 公式 / 表格 / 计算块需要各自专用内容，把普通块包进去只会得到解析错误
//     （这曾是真实缺陷：菜单直接把任何片段套在块上）。
public partial class DocumentView : UserControl
{
    /// <summary>可以"把任意块包进去"的容器片段：内容随意的语义框与结构块。</summary>
    private static readonly HashSet<string> WrapSafeSnippets = new(StringComparer.Ordinal)
    {
        "sem.note", "sem.info", "sem.tip", "sem.warning", "sem.danger", "sem.attention",
        "sem.example", "sem.definition", "sem.quote", "sem.comment", "sem.result",
        "sem.task", "sem.todo",
        "str.section", "str.summary", "str.collapse", "str.tabs", "str.columns",
    };

    /// <summary>
    /// 包裹此块（容器化）：只放行"内容随意"的容器。
    /// <para>
    /// 被拒的类型都说明白代价：插图要图注与图片语法、公式要公式体、表格要表格行、计算块要语句——
    /// 把普通块包进去会得到解析错误，正确的做法是「插入块 → …」插空骨架再填内容。
    /// </para>
    /// </summary>
    internal bool TryWrapBlockInSnippet(PrtBlock block, string snippetId, out string reason)
    {
        ArgumentNullException.ThrowIfNull(block);

        if (!TryCheckWrapSnippet(snippetId, out reason))
        {
            return false;
        }

        if (block.Line <= 0)
        {
            reason = Localizer.T("reason.convert.noline");
            return false;
        }

        return WrapBlockInSnippet(block, snippetId);
    }

    /// <summary>
    /// 包裹**块选区**（§4.5 第 1 行：块选区 +「包裹进…」）：
    /// 单选等同于包裹该块；多选要求这些块在源码上**连续**（中间夹着没选中的块就拒绝，
    /// 否则会把没选中的内容一并包进去）。
    /// </summary>
    internal bool WrapSelectionInSnippet(string snippetId, out string reason)
    {
        reason = string.Empty;

        if (!TryCheckWrapSnippet(snippetId, out reason))
        {
            return false;
        }

        var ordered = OrderedSelection();
        if (ordered.Count == 0)
        {
            reason = Localizer.T("reason.convert.noselection");
            return false;
        }

        if (ordered.Count == 1)
        {
            return ordered[0].Line > 0 && WrapBlockInSnippet(ordered[0], snippetId);
        }

        // 连续性：按文档顺序的相邻性判断，避免把未选中的块一起包进去。
        var all = FlattenedBlocks();
        var indices = new List<int>(ordered.Count);
        foreach (var block in ordered)
        {
            var index = all.FindIndex(candidate => ReferenceEquals(candidate, block));
            if (index < 0)
            {
                reason = Localizer.T("reason.convert.notfound");
                return false;
            }

            indices.Add(index);
        }

        indices.Sort();
        for (var i = 1; i < indices.Count; i++)
        {
            if (indices[i] != indices[i - 1] + 1)
            {
                reason = Localizer.T("reason.convert.discontinuous");
                return false;
            }
        }

        var first = all[indices[0]];
        var last = all[indices[^1]];
        if (!TryGetBlockSourceSpan(first, out var start, out _)
            || !TryGetBlockSourceSpan(last, out _, out var end))
        {
            reason = Localizer.T("reason.convert.norange");
            return false;
        }

        Editor.Select(start, end - start);
        ApplySnippet(snippetId);
        _debounce.Stop();
        ClearBlockSelection(report: false);
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.convert.wrapped", ordered.Count));
        return true;
    }

    /// <summary>包裹片段的**白名单**判定（容器化与"包不进去"的拒绝口径都走这里）。</summary>
    private static bool TryCheckWrapSnippet(string snippetId, out string reason)
    {
        reason = string.Empty;
        if (WrapSafeSnippets.Contains(snippetId))
        {
            return true;
        }

        reason = snippetId switch
        {
            "str.figure" => Localizer.T("reason.convert.figure"),
            "str.equation" => Localizer.T("reason.convert.equation"),
            "str.table" => Localizer.T("reason.convert.table"),
            "base.pipe" => Localizer.T("reason.convert.pipe"),
            _ when snippetId.StartsWith("cmp.", StringComparison.Ordinal)
                => Localizer.T("reason.convert.compute"),
            _ when snippetId.StartsWith("in.", StringComparison.Ordinal)
                => Localizer.T("reason.convert.inline"),
            _ when snippetId.StartsWith("base.", StringComparison.Ordinal)
                => Localizer.T("reason.convert.base"),
            _ => Localizer.T("reason.convert.unknown", snippetId),
        };

        return false;
    }

    // ─────────────────────────────── 章节层级（§4.5 第 4 行） ───────────────────────────────

    /// <summary>
    /// 章节降级：把该章节挪到**上一个同级章节**的内容末尾（成为它的下一级）。
    /// <para>复用块拖放的移动手术：同一份"剪下 → 按落点补前缀插回"，因此同样一步撤销。</para>
    /// </summary>
    internal bool DemoteSection(SectionBlock section, out string reason)
    {
        ArgumentNullException.ThrowIfNull(section);
        reason = string.Empty;

        if (!TryFindPreviousSiblingSection(section, out var previous))
        {
            reason = Localizer.T("reason.convert.firstchapter");
            return false;
        }

        return MoveBlockTo(section, previous, BlockDropPlacement.Inside, out reason);
    }

    /// <summary>章节升级：把该章节挪到**父章节**之后（成为与父同级）。</summary>
    internal bool PromoteSection(SectionBlock section, out string reason)
    {
        ArgumentNullException.ThrowIfNull(section);
        reason = string.Empty;

        if (!TryFindParent(section, out var parent) || parent is not SectionBlock parentSection)
        {
            reason = Localizer.T("reason.convert.outermost");
            return false;
        }

        return MoveBlockTo(section, parentSection, BlockDropPlacement.After, out reason);
    }

    /// <summary>同一父容器里、位于该章节之前的最后一个同级章节。</summary>
    private bool TryFindPreviousSiblingSection(SectionBlock section, out SectionBlock previous)
    {
        previous = null!;
        if (!TryFindParent(section, out var parent))
        {
            return false;
        }

        var siblings = parent switch
        {
            // 顶层块：父为文档（TryFindParent 对顶层返回 true 且 parent 为 null）。
            null => Document?.Root.Children ?? (IReadOnlyList<PrtBlock>)Array.Empty<PrtBlock>(),
            SectionBlock parentSection => parentSection.Children,
            _ => (IReadOnlyList<PrtBlock>)Array.Empty<PrtBlock>(),
        };

        SectionBlock? found = null;
        foreach (var sibling in siblings)
        {
            if (ReferenceEquals(sibling, section))
            {
                break;
            }

            if (sibling is SectionBlock candidate)
            {
                found = candidate;
            }
        }

        if (found is null)
        {
            return false;
        }

        previous = found;
        return true;
    }

    /// <summary>把该块整段换成目录指令 `[[contents]]`（只对**叶子块**，避免连子树一起删掉）。</summary>
    internal bool ConvertBlockToContents(PrtBlock block, out string reason)
    {
        ArgumentNullException.ThrowIfNull(block);
        reason = string.Empty;

        if (block is DocumentBlock or SectionBlock)
        {
            reason = Localizer.T("reason.convert.sectionchildren");
            return false;
        }

        if (Rendering.VirtualPreviewBuilder.ChildrenOf(block).Any())
        {
            reason = Localizer.T("reason.convert.haschildren");
            return false;
        }

        return ReplaceBlockSource(block, "[[contents]]", Localizer.T("status.convert.tocontents"));
    }

    /// <summary>
    /// 解开容器：去掉容器**自身**的那层表达，内容原样留下。
    /// <para>
    /// 两类容器分开处理，因为"容器自身"是什么不一样：
    ///   · **围栏容器**（`::: note … ::: end note` 等）：容器是那两行围栏，内容行**原样保留**
    ///     （它们带着外层引用 / 列表的前缀，解开后仍然待在原来的环境里）；
    ///   · **引用块**（`&gt; …`）：容器就是逐行前缀本身，所以逐行去掉引用前缀。
    /// </para>
    /// </summary>
    internal bool UnwrapBlock(PrtBlock block, out string reason)
    {
        ArgumentNullException.ThrowIfNull(block);
        reason = string.Empty;

        if (block.Line <= 0)
        {
            reason = Localizer.T("reason.convert.noline");
            return false;
        }

        var newline = Newline;
        var lastLine = Math.Max(block.Line, block.EndLine);

        if (TryGetFenceLines(block, lastLine, out var openLine, out var closeLine))
        {
            if (closeLine <= openLine + 1)
            {
                reason = Localizer.T("reason.convert.emptyfence");
                return false;
            }

            var lines = new List<string>();
            for (var line = openLine + 1; line < closeLine; line++)
            {
                if (TryGetLineText(line, out var text))
                {
                    lines.Add(text);
                }
            }

            return ReplaceBlockSource(block, string.Join(newline, lines), Localizer.T("status.convert.unwrapped"));
        }

        if (block is QuoteBlock)
        {
            var lines = new List<string>();
            for (var line = block.Line; line <= lastLine; line++)
            {
                if (!TryGetLineText(line, out var text))
                {
                    continue;
                }

                var prefix = Document?.Prefixes.PrefixOf(line) ?? string.Empty;
                lines.Add(prefix.Length > 0 && text.StartsWith(prefix, StringComparison.Ordinal)
                    ? text[prefix.Length..]
                    : text);
            }

            if (lines.Count == 0 || lines.TrueForAll(string.IsNullOrWhiteSpace))
            {
                reason = Localizer.T("reason.convert.emptyquote");
                return false;
            }

            return ReplaceBlockSource(block, string.Join(newline, lines), Localizer.T("status.convert.unquoted"));
        }

        reason = Localizer.T("reason.convert.notunwrap");
        return false;
    }

    /// <summary>
    /// 该块是不是"开始围栏 + 结束围栏"形态；是则给出这两行的行号。
    /// 判定看实际行文本（而不是块类型清单），这样语义框 / 章节 / 摘要 / 折叠 / 标签页 / 分栏 / 代码都能覆盖。
    /// </summary>
    private bool TryGetFenceLines(PrtBlock block, int lastLine, out int openLine, out int closeLine)
    {
        openLine = 0;
        closeLine = 0;

        if (lastLine <= block.Line)
        {
            return false;
        }

        if (!TryGetLineText(block.Line, out var firstLine) || !TryGetLineText(lastLine, out var endLineText))
        {
            return false;
        }

        if (!firstLine.TrimStart().StartsWith(":::", StringComparison.Ordinal)
            || !endLineText.TrimStart().StartsWith("::: end", StringComparison.Ordinal))
        {
            return false;
        }

        openLine = block.Line;
        closeLine = lastLine;
        return true;
    }
}
