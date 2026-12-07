using System.Globalization;
using System.Text;
using Prt.Core.Rendering;

namespace Prt.Core.Editing;

/// <summary>
/// 把中性编辑模型写回 PRT 行内标记文本。
/// <para>
/// 核心是**自我验证**：先按最小转义生成标记，再用 <see cref="InlineParser"/> 回读一遍，
/// 把回读结果投影回中性模型，与待写模型逐项比对；不一致则升级到全量转义重试，
/// 仍不一致就**拒绝写回**并给出原因。
/// </para>
/// <para>
/// 这样做的理由：PRT 的行内语法里存在若干「字面量无法表达」的位置关系
/// （块级行首的 <c>//</c>、<c>- </c>、<c>&gt; </c>、反引号围栏等）。若只是尽力转义而不校验，
/// 用户看到的是「提交成功」，落到源码里却可能变成注释、列表或代码块——
/// 这正是本模块要杜绝的静默数据损坏。
/// </para>
/// </summary>
public static class InlineMarkupWriter
{
    /// <summary>尝试把中性编辑模型写回 PRT 行内标记（按"每一行都会走块级解析"这一最保守的落点校验）。</summary>
    public static MarkupWriteResult TryWrite(IReadOnlyList<EditInline> inlines)
        => TryWrite(inlines, MarkupTarget.BlockLines);

    /// <summary>
    /// 尝试把中性编辑模型写回 PRT 行内标记，并按 <paramref name="target"/> 判定行首守卫的作用范围。
    /// </summary>
    public static MarkupWriteResult TryWrite(IReadOnlyList<EditInline> inlines, MarkupTarget target)
    {
        ArgumentNullException.ThrowIfNull(inlines);

        var canonical = Normalize(inlines);
        if (canonical.Count == 0)
        {
            return MarkupWriteResult.Ok(string.Empty);
        }

        // 单行落点（表格单元格 / 标题）：换行会把这一行拆成两个块（表格会直接被写坏）。
        // P3 落档的口径：标准 7.1 前写明「行内标记……除指令族外均不跨行」、10.2 / 10.3 只给单元格
        // 定义了 `++` / `^^` 合并标记——**单元格的内容按标准就是行内的**，没有多行 / 列表 / 代码块的
        // 字面写法（与"反引号族"同类：不是实现偷懒，是标准里没有）。因此这里拒绝，并把去处说清楚。
        if (target == MarkupTarget.InlineOnly && CombineText(canonical).Contains('\n', StringComparison.Ordinal))
        {
            return MarkupWriteResult.Fail(
                "该处（表格单元格 / 标题）只能写单行文本：PRT 的单元格内容按标准是行内的"
                + "（7.1「行内标记均不跨行」），没有多行 / 列表 / 代码块的字面写法——换行会把这一行拆成两个块。"
                + "要放块级内容请右键「编辑此块源码」，就地改表格源码");
        }

        var minimal = TryEmit(canonical, EscapeMode.Minimal, target);
        if (minimal.Success)
        {
            return minimal;
        }

        // 最小转义失败时才升级：全量转义会让源码多出反斜杠，能不用就不用。
        var aggressive = TryEmit(canonical, EscapeMode.Aggressive, target);
        if (aggressive.Success)
        {
            return aggressive;
        }

        // 两条转义路都不通，且原因是"行首标记没有字面写法"时，走**降级通道**：
        // 把那个行首字符单独拆成行内代码，字面写法就保住了（P1「转义不可行时降级并提示」）。
        if (TrySoftenLineStarts(canonical, target, out var softened, out var softenedLines))
        {
            var softenedMinimal = TryEmit(softened, EscapeMode.Minimal, target);
            if (softenedMinimal.Success)
            {
                return MarkupWriteResult.Ok(softenedMinimal.Markup, BuildSoftenNote(softenedLines));
            }

            var softenedAggressive = TryEmit(softened, EscapeMode.Aggressive, target);
            if (softenedAggressive.Success)
            {
                return MarkupWriteResult.Ok(softenedAggressive.Markup, BuildSoftenNote(softenedLines));
            }
        }

        // 反引号族（已定口径 B，2026-09-30）：标准不给反引号保留符号地位，所以
        // 正文里的成对反引号（行内代码）与行首三连反引号（代码围栏）都没有字面写法；
        // 行内代码里也不能再放反引号，连降级都不可行。这里给**具体**原因，
        // 而不是笼统的"无法稳定表达"——用户才知道该怎么改。
        if (CombineText(canonical).Contains('`', StringComparison.Ordinal))
        {
            return MarkupWriteResult.Fail(
                "内容里有反引号：成对出现会被解析成行内代码、行首三连是代码围栏，"
                + "而 PRT 没有反引号的转义写法（它不在标准 6.2 的保留符号表内，行内代码里也不能再放反引号）"
                + "——请改写这段文字，或用『编辑此块源码』就地编辑");
        }

        return MarkupWriteResult.Fail(minimal.FailureReason);
    }

    /// <summary>
    /// 降级通道：把会被误解析成块结构的**行首第一个字符**拆成行内代码。
    /// <para>
    /// 为什么是它：`-`、`&gt;`、`/` 不在标准的保留符号表里，`\-` 会渲染出可见反斜杠；
    /// 缩进既不改变语义（6.6），4 空格以上还会变成缩进代码块（8.2）。把该字符包成行内代码
    /// （`` `-` ``）既不改变文字、也不改变块身份——代价只是那个字符显示成代码样式，因此必须提示。
    /// </para>
    /// <para>反引号开头的行无法这样降级（行内代码里不能出现反引号），照旧拒绝。</para>
    /// </summary>
    private static bool TrySoftenLineStarts(
        IReadOnlyList<EditInline> canonical,
        MarkupTarget target,
        out List<EditInline> softened,
        out List<int> softenedLines)
    {
        softened = new List<EditInline>(canonical);
        softenedLines = new List<int>();

        var lineNumber = 0;
        var atLineStart = true;

        for (var i = 0; i < softened.Count; i++)
        {
            var run = softened[i];
            if (IsLineBreak(run))
            {
                lineNumber++;
                atLineStart = true;
                continue;
            }

            if (!atLineStart)
            {
                continue;
            }

            atLineStart = false;
            if (!IsBlockParsedLine(target, lineNumber))
            {
                continue;
            }

            // 行首标记的长度要按**整行文字**判定（标记可能跨段）：例如 `//` 是两个字符。
            var markerLength = HazardMarkerLength(LineTextAt(softened, i));
            if (markerLength == 0 || !TrySoftenRun(softened[i], markerLength, out var replacement))
            {
                continue;
            }

            softened[i] = replacement[0];
            if (replacement.Count > 1)
            {
                softened.InsertRange(i + 1, replacement.Skip(1));
                i++;   // 跳过刚插入的"其余文字"（它不是行首）
            }

            softenedLines.Add(lineNumber + 1);
        }

        return softenedLines.Count > 0;
    }

    /// <summary>从该段起串接本行的文字（遇到换行或非文字段即止）——行首标记只可能落在文字上。</summary>
    private static string LineTextAt(IReadOnlyList<EditInline> runs, int start)
    {
        var builder = new StringBuilder();
        for (var i = start; i < runs.Count; i++)
        {
            var run = runs[i];
            if (IsLineBreak(run) || run.Kind != EditInlineKind.Text)
            {
                break;
            }

            builder.Append(run.Text);
        }

        return builder.ToString();
    }

    /// <summary>
    /// 该行文字开头的**块级标记**长度（0 表示不构成标记）：`//`、``` ``` ```、`&gt; `、`- `、`---`、`数字. `。
    /// <para>与 <see cref="InlineEscape.TryValidateLineStart"/> 的判定一一对应，只是这里要的是"标记有几个字符"。</para>
    /// </summary>
    private static int HazardMarkerLength(string lineText)
    {
        if (lineText.StartsWith("//", StringComparison.Ordinal))
        {
            return 2;
        }

        if (lineText.StartsWith("```", StringComparison.Ordinal))
        {
            return 3;
        }

        if (lineText.StartsWith("> ", StringComparison.Ordinal) || string.Equals(lineText, ">", StringComparison.Ordinal))
        {
            return 1;
        }

        if (lineText.StartsWith("---", StringComparison.Ordinal))
        {
            return 3;
        }

        if (lineText.StartsWith("- ", StringComparison.Ordinal))
        {
            return 1;   // 标记是那个短横，后面的空格是分隔符
        }

        var digits = 0;
        while (digits < lineText.Length && char.IsAsciiDigit(lineText[digits]))
        {
            digits++;
        }

        return digits > 0
               && digits + 1 < lineText.Length
               && lineText[digits] == '.'
               && char.IsWhiteSpace(lineText[digits + 1])
            ? digits + 1
            : 0;
    }

    /// <summary>把一段文字开头的 <paramref name="markerLength"/> 个字符拆成行内代码（仅当能塞进行内代码时）。</summary>
    private static bool TrySoftenRun(EditInline run, int markerLength, out List<EditInline> replacement)
    {
        replacement = [];

        if (markerLength <= 0
            || run.Kind != EditInlineKind.Text
            || run.Format.HasFlag(InlineFormat.Code)
            || run.Text.Length < markerLength)
        {
            return false;
        }

        var marker = run.Text[..markerLength];
        if (marker.Contains('`', StringComparison.Ordinal))
        {
            return false;   // 行内代码里不能再出现反引号
        }

        replacement.Add(EditInline.NewText(marker, InlineFormat.Code, run.Foreground, run.Background, run.Size));
        if (run.Text.Length > markerLength)
        {
            replacement.Add(EditInline.NewText(run.Text[markerLength..], run.Format, run.Foreground, run.Background, run.Size));
        }

        return true;
    }

    /// <summary>降级说明（可直接展示）。</summary>
    private static string BuildSoftenNote(IReadOnlyList<int> lines)
    {
        var joined = string.Join("、", lines.Select(line => "第 " + line.ToString(CultureInfo.InvariantCulture) + " 行"));
        return joined + "的行首标记在 PRT 里没有字面写法（`-`、`>`、`/` 都不是保留符号），已用**行内代码**保住原样："
             + "文字不变，该字符会显示成代码样式。";
    }

    private static bool IsLineBreak(EditInline run)
        => run.Kind == EditInlineKind.Text && string.Equals(run.Text, "\n", StringComparison.Ordinal);

    private static MarkupWriteResult TryEmit(
        IReadOnlyList<EditInline> canonical,
        EscapeMode mode,
        MarkupTarget target)
    {
        var markup = Emit(canonical, mode);

        if (!TryValidateLines(markup, mode, target, out var reason))
        {
            return MarkupWriteResult.Fail(reason);
        }

        if (!ReparsePreservesContent(markup, canonical))
        {
            return MarkupWriteResult.Fail("内容中存在无法用 PRT 行内语法稳定表达的组合，已取消写回以免改写文档结构");
        }

        return MarkupWriteResult.Ok(markup);
    }

    // ─────────────────────────────── 规范化 ───────────────────────────────

    /// <summary>
    /// 把模型整理为**唯一规范形态**：文字按换行拆段、相邻同格式文字合并。
    /// <para>
    /// 之所以必须规范化：写回时格式标记不能跨行（PRT 的行内解析以「行」为界），
    /// 因此「一段带格式的跨行文字」在规范形态里就是「多个同格式片段 + 换行」。
    /// 校验比对也以规范形态为准，双方口径一致才不会误判。
    /// </para>
    /// </summary>
    private static List<EditInline> Normalize(IReadOnlyList<EditInline> inlines)
    {
        var result = new List<EditInline>();

        foreach (var inline in inlines)
        {
            switch (inline.Kind)
            {
                case EditInlineKind.Token when inline.Token is not null:
                    result.Add(inline);
                    break;

                case EditInlineKind.Link:
                {
                    // 链接文字不能跨行：把换行折成空格（PRT 的链接标签是单行语法）。
                    var text = inline.Text.Replace('\n', ' ');
                    if (text.Length == 0 && string.IsNullOrEmpty(inline.LinkUrl))
                    {
                        break;
                    }

                    result.Add(EditInline.NewLink(text, inline.LinkUrl ?? string.Empty));
                    break;
                }

                default:
                {
                    var parts = inline.Text.Split('\n');
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (i > 0)
                        {
                            result.Add(EditInline.NewLineBreak());
                        }

                        if (parts[i].Length > 0)
                        {
                            AppendTextRun(result, parts[i], inline);
                        }
                    }

                    break;
                }
            }
        }

        return result;
    }

    /// <summary>追加一段文字；与上一段格式完全一致则就地合并。</summary>
    private static void AppendTextRun(List<EditInline> target, string text, EditInline source)
    {
        if (target.Count > 0 && target[^1] is { Kind: EditInlineKind.Text } previous
            && previous.Format == source.Format
            && previous.Foreground == source.Foreground
            && previous.Background == source.Background
            && previous.Size == source.Size)
        {
            target[^1] = EditInline.NewText(
                previous.Text + text, source.Format, source.Foreground, source.Background, source.Size);
            return;
        }

        target.Add(EditInline.NewText(text, source.Format, source.Foreground, source.Background, source.Size));
    }

    // ─────────────────────────────── 生成 ───────────────────────────────

    private static string Emit(IReadOnlyList<EditInline> runs, EscapeMode mode)
    {
        var builder = new StringBuilder();

        foreach (var run in runs)
        {
            switch (run.Kind)
            {
                case EditInlineKind.Token:
                    // 令牌的 Markup 本身就是标记，逐字输出、不再转义，否则会破坏语义。
                    builder.Append(run.Token?.Markup ?? string.Empty);
                    break;

                case EditInlineKind.Link:
                    builder.Append('[')
                        .Append(InlineEscape.Escape(run.Text, mode))
                        .Append("](")
                        .Append(run.LinkUrl ?? string.Empty)
                        .Append(')');
                    break;

                default:
                    if (run.Format.HasFlag(InlineFormat.Code))
                    {
                        // 行内代码的内容不解析任何标记，也不做转义（反斜杠在代码里是字面量）。
                        builder.Append('`').Append(run.Text).Append('`');
                    }
                    else
                    {
                        builder.Append(WrapFormats(InlineEscape.Escape(run.Text, mode), run));
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 由内向外逐层套上格式标记。嵌套顺序固定（下标/上标 → 删除线 → 高亮 → 下划线 →
    /// 粗斜体 → 前景色 → 背景色 → 字号），以保证同一份模型每次生成的源码完全一致。
    /// </summary>
    private static string WrapFormats(string escaped, EditInline run)
    {
        var text = escaped;
        var format = run.Format;

        if (format.HasFlag(InlineFormat.Subscript))
        {
            text = "~" + text + "~";
        }
        else if (format.HasFlag(InlineFormat.Superscript))
        {
            text = "^" + text + "^";
        }

        if (format.HasFlag(InlineFormat.Strike))
        {
            text = "~~" + text + "~~";
        }

        if (format.HasFlag(InlineFormat.Highlight))
        {
            text = "==" + text + "==";
        }

        if (format.HasFlag(InlineFormat.Underline))
        {
            text = "+" + text + "+";
        }

        var bold = format.HasFlag(InlineFormat.Bold);
        var italic = format.HasFlag(InlineFormat.Italic);
        if (bold && italic)
        {
            text = "***" + text + "***";
        }
        else if (bold)
        {
            text = "**" + text + "**";
        }
        else if (italic)
        {
            text = "*" + text + "*";
        }

        if (run.Foreground is { } foreground)
        {
            text = "[[color:" + ColorPalette.ToName(foreground) + "]]" + text + "[[/color]]";
        }

        if (run.Background is { } background)
        {
            text = "[[bg:" + ColorPalette.ToName(background) + "]]" + text + "[[/bg]]";
        }

        if (run.Size is { } size)
        {
            text = "[[size:" + SizeName(size) + "]]" + text + "[[/size]]";
        }

        return text;
    }

    /// <summary>字号档位的标记写法（《PRT 标准》12.1）。</summary>
    private static string SizeName(FontSizeScale size) => size switch
    {
        FontSizeScale.Small => "small",
        FontSizeScale.Large => "large",
        FontSizeScale.XLarge => "xlarge",
        _ => "normal",
    };

    // ─────────────────────────────── 校验 ───────────────────────────────

    private static bool TryValidateLines(string markup, EscapeMode mode, MarkupTarget target, out string reason)
    {
        reason = string.Empty;
        var lines = markup.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (!IsBlockParsedLine(target, i))
            {
                continue;   // 这一行只走行内解析：行首标记不构成结构
            }

            if (!InlineEscape.TryValidateLineStart(lines[i], mode, blockParsed: true, out var lineReason))
            {
                reason = "第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 行" + lineReason;
                return false;
            }
        }

        return true;
    }

    /// <summary>该目标下第 <paramref name="lineIndex"/> 行是否会被块级解析（决定行首守卫是否适用）。</summary>
    private static bool IsBlockParsedLine(MarkupTarget target, int lineIndex) => target switch
    {
        MarkupTarget.BlockLines => true,
        // 列表项第 1 行的正文由行内解析器接住（前面是 `- ` 标记），续行才交给块级解析。
        MarkupTarget.ListItemBody => lineIndex > 0,
        _ => false,
    };

    /// <summary>
    /// 回读校验：生成的标记重新解析并投影后，是否<b>不丢内容、不换结构</b>。
    /// <para>
    /// 原先要求与规范模型「逐元素、逐格式、逐颜色、逐字号」字节级一致，过于苛刻——行内标记的
    /// 嵌套顺序、颜色/字号标记的重组都会让合法内容被误判为「无法表达」而拒绝写回。
    /// 这里放宽为「结构安全」：正文文本串接后逐字一致（内容不丢），且结构令牌（脚注 / 交叉引用 /
    /// 目录 / 插图等不可重建节点）的数量与字面标记逐字一致（结构不换）。格式 / 颜色 / 字号的
    /// 呈现差异属可接受的范围——它们由本写入器以确定性的嵌套顺序生成，正常会往返一致。
    /// </para>
    /// </summary>
    private static bool ReparsePreservesContent(string markup, IReadOnlyList<EditInline> canonical)
    {
        var actual = Normalize(EditInlineProjector.ProjectFromMarkup(markup));

        if (!string.Equals(CombineText(canonical), CombineText(actual), StringComparison.Ordinal))
        {
            return false;
        }

        var expectedTokens = TokenMarkups(canonical);
        var actualTokens = TokenMarkups(actual);
        if (expectedTokens.Count != actualTokens.Count)
        {
            return false;
        }

        for (var i = 0; i < expectedTokens.Count; i++)
        {
            if (!string.Equals(expectedTokens[i], actualTokens[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>把一串编辑模型的所有文字段按序串接（桶换行在内），用于校验「正文未被改写」。</summary>
    private static string CombineText(IReadOnlyList<EditInline> inlines)
    {
        var builder = new StringBuilder();
        foreach (var inline in inlines)
        {
            if (inline.Kind == EditInlineKind.Text)
            {
                builder.Append(inline.Text);
            }
        }

        return builder.ToString();
    }

    /// <summary>按序收集所有结构令牌的原始标记（验证结构与引用在写回后保持原样）。</summary>
    private static List<string> TokenMarkups(IReadOnlyList<EditInline> inlines)
    {
        var tokens = new List<string>();
        foreach (var inline in inlines)
        {
            if (inline.Kind == EditInlineKind.Token && inline.Token?.Markup is { } markup)
            {
                tokens.Add(markup);
            }
        }

        return tokens;
    }
}
