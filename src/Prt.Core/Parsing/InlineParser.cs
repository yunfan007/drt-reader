using System.Text;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 行内标记解析器，实现《PRT 标准》第 7 章的行内语法与 6.4 节的歧义判定优先级。
/// <para>优先级（自上而下先命中者优先，标准 6.4）：转义 → 行内代码 → 双花括号插值 →
/// 单花括号术语链接 → 双波浪删除线 → 单波浪下标 → 双括号指令 → 方括号链接/图片 →
/// 双等号高亮 → 成对加号下划线 → 上标/脚注 → 内联注释 → 强调（三星/双星/单星/下划线）。</para>
/// </summary>
internal sealed class InlineParser
{
    private readonly string _text;
    private readonly int _line;
    private readonly int _baseColumn;
    private readonly PrtOptions _options;
    private readonly DiagnosticBag _diagnostics;

    private InlineParser(string text, int line, int column, PrtOptions options, DiagnosticBag diagnostics)
    {
        _text = text;
        _line = line;
        _baseColumn = column;
        _options = options;
        _diagnostics = diagnostics;
    }

    /// <summary>解析一行内的行内标记序列。</summary>
    public static List<PrtInline> Parse(
        string text,
        int line,
        int column,
        PrtOptions options,
        DiagnosticBag diagnostics)
    {
        var parser = new InlineParser(text, line, column, options, diagnostics);
        return parser.ParseRange(0, text.Length);
    }

    /// <summary>取行内纯文本（用于标题、目录、引用默认文本等）。</summary>
    public static string ToPlainText(IEnumerable<PrtInline> inlines)
    {
        var sb = new StringBuilder();
        AppendPlainText(sb, inlines);
        return sb.ToString();
    }

    private static void AppendPlainText(StringBuilder sb, IEnumerable<PrtInline> inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case TextInline t: sb.Append(t.Text); break;
                case CodeInline c: sb.Append(c.Text); break;
                case EmphasisInline e: AppendPlainText(sb, e.Children); break;
                case StrikeInline s: AppendPlainText(sb, s.Children); break;
                case HighlightInline h: AppendPlainText(sb, h.Children); break;
                case UnderlineInline u: AppendPlainText(sb, u.Children); break;
                case SuperscriptInline sup: AppendPlainText(sb, sup.Children); break;
                case SubscriptInline sub: AppendPlainText(sb, sub.Children); break;
                case ColorInline col: AppendPlainText(sb, col.Children); break;
                case BackgroundColorInline bg: AppendPlainText(sb, bg.Children); break;
                case SizeInline size: AppendPlainText(sb, size.Children); break;
                case LinkInline link:
                    if (link.IsImage)
                    {
                        sb.Append(link.Alt);
                    }
                    else
                    {
                        AppendPlainText(sb, link.Children);
                    }
                    break;
                case FootnoteInline f: break;
                case KbdInline k: sb.Append('[').Append(k.Keys).Append(']'); break;
                case ContentsInline: break;
                case RefInline r: sb.Append(r.DisplayText ?? r.TargetId); break;
                case TermLinkInline t2: sb.Append(t2.DisplayText ?? t2.Key); break;
                case InterpolationInline i: sb.Append(i.LiteralText); break;
                case DateLiteralInline d: sb.Append(d.Text); break;
                case LineBreakInline: sb.Append(' '); break;
                case OutputPortInline o:
                    // 纯文本视图（标题、目录、引用默认文本）里没有「就地显示」的位置语义，
                    // 已回填则取回填文本，未回填保留降级原文。
                    sb.Append(o.Value ?? ("output:" + o.PortId));
                    break;
                case LiteralInline l: sb.Append(l.Text); break;
            }
        }
    }

    /// <summary>
    /// 记录节点在被解析行内文本内的源码区间（§5.1 映射层第 8 条）：
    /// 起点是节点的文本偏移，终点为排他边界，两者都是被解析文本内的绝对索引。
    /// </summary>
    private static void SetSpan(PrtInline node, int start, int end)
    {
        node.SourceSpan = new InlineSpan(start, end - start);
    }

    /// <summary>
    /// 把累积的字面量冲刷成一个文本节点。原先它是 <see cref="ParseRange"/> 里的局部函数——
    /// 标准 11.4（三）规定局部函数计入其所在方法的行数，且现在多个行内分支助手都要用它。
    /// </summary>
    private static void FlushLiteral(List<PrtInline> result, StringBuilder literal)
    {
        if (literal.Length == 0)
        {
            return;
        }

        result.Add(new TextInline(literal.ToString()));
        literal.Clear();
    }

    /// <summary>
    /// 反斜杠转义（最高优先级，标准 6.3）：`\\` 出字面反斜杠、保留符号出该符号本身、
    /// 其它字符按「反斜杠 + 原字符」原样输出。
    /// </summary>
    private bool TryParseEscape(int i, int end, StringBuilder literal, out int next)
    {
        next = i;
        if (_text[i] != '\\')
        {
            return false;
        }

        if (i + 1 < end)
        {
            var escaped = _text[i + 1];
            if (escaped == '\\')
            {
                literal.Append('\\');
            }
            else if (ParsingHelpers.ReservedSymbols.Contains(escaped))
            {
                literal.Append(escaped);
            }
            else
            {
                literal.Append('\\').Append(escaped);
            }

            next = i + 2;
            return true;
        }

        literal.Append('\\');
        next = i + 1;
        return true;
    }

    /// <summary>行内代码：成对反引号之间**不再进行任何标记判定**；未闭合则不算命中（按字面走）。</summary>
    private bool TryParseCodeSpan(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = _text.IndexOf('`', i + 1);
        if (close < 0 || close >= end)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var code = new CodeInline(_text[(i + 1)..close]) { Line = _line, Column = column };
        SetSpan(code, i, close + 1);
        result.Add(code);
        next = close + 1;
        return true;
    }

    /// <summary>双花括号插值 `{{…}}`：此处仅构造节点，渲染阶段按第 13 章降级为原文。</summary>
    private bool TryParseInterpolation(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = _text.IndexOf("}}", i + 2, StringComparison.Ordinal);
        if (close < 0 || close >= end)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var interpolation = new InterpolationInline(_text[(i + 2)..close]) { Line = _line, Column = column };
        SetSpan(interpolation, i, close + 2);
        result.Add(interpolation);
        next = close + 2;
        return true;
    }

    /// <summary>单花括号术语链接 `{键}` / `{键|显示}`；键为空则不算命中。</summary>
    private bool TryParseTermLink(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = FindChar('}', i + 1, end);
        if (close < 0)
        {
            return false;
        }

        var (key, display) = SplitKeyAndDisplay(_text[(i + 1)..close]);
        if (key.Length == 0)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var term = new TermLinkInline { Key = key, DisplayText = display, Line = _line, Column = column };
        SetSpan(term, i, close + 1);
        result.Add(term);
        next = close + 1;
        return true;
    }
    /// <summary>双波浪删除线 `~~…~~`：内部继续走完整的行内解析。</summary>
    private bool TryParseStrike(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = _text.IndexOf("~~", i + 2, StringComparison.Ordinal);
        if (close < 0 || close >= end)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var node = new StrikeInline { Line = _line, Column = column };
        node.Children.AddRange(ParseRange(i + 2, close));
        SetSpan(node, i, close + 2);
        result.Add(node);
        next = close + 2;
        return true;
    }

    /// <summary>单波浪下标 `~…~`（至少一个字符）。</summary>
    private bool TryParseSubscript(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = FindChar('~', i + 1, end);
        if (close < 0 || close <= i + 1)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var node = new SubscriptInline { Line = _line, Column = column };
        node.Children.AddRange(ParseRange(i + 1, close));
        SetSpan(node, i, close + 1);
        result.Add(node);
        next = close + 1;
        return true;
    }

    /// <summary>双括号指令族 `[[…]]`：交给 <see cref="ParseDirective"/> 处理，游标由它推进。</summary>
    private bool TryParseDirectiveFamily(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = _text.IndexOf("]]", i + 2, StringComparison.Ordinal);
        if (close < 0 || close >= end)
        {
            return false;
        }

        var inner = _text[(i + 2)..close];
        FlushLiteral(result, literal);
        var cursor = close + 2;
        ParseDirective(inner, column, i, close + 2, end, result, literal, ref cursor);
        next = cursor;
        return true;
    }

    /// <summary>图片 `![说明](地址)`：先冲刷前置文字再入列，避免与前面的文字换位。</summary>
    private bool TryParseImage(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var imageNode = TryParseLink(i + 1, end, isImage: true, column, out var consumed);
        if (imageNode is null)
        {
            return false;
        }

        FlushLiteral(result, literal);
        result.Add(imageNode);
        next = consumed;
        return true;
    }

    /// <summary>链接 `[文字](地址)`。</summary>
    private bool TryParseLinkNode(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var linkNode = TryParseLink(i, end, isImage: false, column, out var consumed);
        if (linkNode is null)
        {
            return false;
        }

        FlushLiteral(result, literal);
        result.Add(linkNode);
        next = consumed;
        return true;
    }

    /// <summary>双等号高亮 `==…==`（至少一个字符）。</summary>
    private bool TryParseHighlight(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var close = _text.IndexOf("==", i + 2, StringComparison.Ordinal);
        if (close < 0 || close >= end || close <= i + 2)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var node = new HighlightInline { Line = _line, Column = column };
        node.Children.AddRange(ParseRange(i + 2, close));
        SetSpan(node, i, close + 2);
        result.Add(node);
        next = close + 2;
        return true;
    }
    /// <summary>
    /// 行内成对加号为下划线（标准 6.4）。特例：`+` 紧邻 `[[kbd:…]]` 时是组合键连接符，
    /// 按字面输出（标准 7.3）——此时不算命中，交给调用方走字面路径。
    /// </summary>
    private bool TryParseUnderline(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        if (IsKbdSeparatorAhead(i, end))
        {
            return false;
        }

        var close = FindChar('+', i + 1, end);
        if (close < 0 || close <= i + 1)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var node = new UnderlineInline { Line = _line, Column = column };
        node.Children.AddRange(ParseRange(i + 1, close));
        SetSpan(node, i, close + 1);
        result.Add(node);
        next = close + 1;
        return true;
    }

    /// <summary>
    /// `^[` 开头为脚注（内容原样保留），成对 `^…^` 为上标；两者都不成立时不算命中。
    /// </summary>
    private bool TryParseCaret(
        int i,
        int end,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        if (i + 1 < end && _text[i + 1] == '[')
        {
            var footnoteClose = FindChar(']', i + 2, end);
            if (footnoteClose >= 0)
            {
                FlushLiteral(result, literal);
                var footnote = new FootnoteInline
                {
                    Content = _text[(i + 2)..footnoteClose],
                    Line = _line,
                    Column = column,
                };
                SetSpan(footnote, i, footnoteClose + 1);
                result.Add(footnote);
                next = footnoteClose + 1;
                return true;
            }

            return false;
        }

        var close = FindChar('^', i + 1, end);
        if (close < 0 || close <= i + 1)
        {
            return false;
        }

        FlushLiteral(result, literal);
        var node = new SuperscriptInline { Line = _line, Column = column };
        node.Children.AddRange(ParseRange(i + 1, close));
        SetSpan(node, i, close + 1);
        result.Add(node);
        next = close + 1;
        return true;
    }

    /// <summary>内联注释 `%%…%%`：仅在成对出现时触发，内容不进入渲染。</summary>
    private bool TryParseInlineComment(int i, int end, StringBuilder literal, out int next)
    {
        next = i;
        var close = _text.IndexOf("%%", i + 2, StringComparison.Ordinal);
        if (close < 0 || close >= end)
        {
            return false;
        }

        next = close + 2;
        return true;
    }

    /// <summary>
    /// 日期字面量：`@` 前为词边界、后接固定位数日期时间文本、且不以字母数字续接。
    /// 【COMP 不支持】不构造日期值，仅按字面保留（标准 6.2 / 11.2.2 字形回退）。
    /// </summary>
    private bool TryParseDateLiteral(
        int i,
        int end,
        int start,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        if (!IsWordBoundaryBefore(i, start))
        {
            return false;
        }

        var len = MatchDateShape(i + 1, end);
        if (len <= 0 || (i + 1 + len < end && char.IsLetterOrDigit(_text[i + 1 + len])))
        {
            return false;
        }

        FlushLiteral(result, literal);
        var date = new DateLiteralInline(_text.Substring(i, len + 1)) { Line = _line, Column = column };
        SetSpan(date, i, i + 1 + len);
        result.Add(date);
        next = i + 1 + len;
        return true;
    }
    /// <summary>
    /// 强调：三星（加粗斜体）→ 双星（加粗）→ 单星 / 单下划线（斜体）。
    /// 必须先冲刷前置文字再入列（与链接同理），保证「文字**重点**」的先后顺序不被颠倒。
    /// </summary>
    private bool TryAppendEmphasis(
        int i,
        int end,
        char marker,
        int column,
        List<PrtInline> result,
        StringBuilder literal,
        out int next)
    {
        next = i;
        var node = TryParseEmphasis(i, end, marker, column, out var consumed);
        if (node is null)
        {
            return false;
        }

        FlushLiteral(result, literal);
        result.Add(node);
        next = consumed;
        return true;
    }
    private List<PrtInline> ParseRange(int start, int end)
    {
        var result = new List<PrtInline>();
        var literal = new StringBuilder(); var i = start;

        while (i < end)
        {
            var c = _text[i]; var column = _baseColumn + i;

            // 1. 转义（最高优先级，标准 6.3）。
            if (c == '\\' && TryParseEscape(i, end, literal, out var escapeNext))
            {
                i = escapeNext;
                continue;
            }

            // 2. 行内代码：内部不再进行任何标记判定。
            if (c == '`' && TryParseCodeSpan(i, end, column, result, literal, out var codeNext))
            {
                i = codeNext;
                continue;
            }

            // 3. 双花括号插值（优先于单花括号术语链接）。
            if (c == '{' && i + 1 < end && _text[i + 1] == '{'
                && TryParseInterpolation(i, end, column, result, literal, out var interpolationNext))
            {
                i = interpolationNext;
                continue;
            }

            // 4. 单花括号术语链接。
            if (c == '{' && TryParseTermLink(i, end, column, result, literal, out var termNext))
            {
                i = termNext;
                continue;
            }

            // 5. 双波浪删除线优先于单波浪下标。
            if (c == '~' && i + 1 < end && _text[i + 1] == '~'
                && TryParseStrike(i, end, column, result, literal, out var strikeNext))
            {
                i = strikeNext;
                continue;
            }

            if (c == '~' && TryParseSubscript(i, end, column, result, literal, out var subscriptNext))
            {
                i = subscriptNext;
                continue;
            }

            // 6. 双括号指令族；单个方括号与圆括号组合判定为链接；前置 ! 判定为图片。
            if (c == '[' && i + 1 < end && _text[i + 1] == '['
                && TryParseDirectiveFamily(i, end, column, result, literal, out var directiveNext))
            {
                i = directiveNext;
                continue;
            }

            if (c == '!' && i + 1 < end && _text[i + 1] == '['
                && TryParseImage(i, end, column, result, literal, out var imageNext))
            {
                i = imageNext;
                continue;
            }

            if (c == '[' && TryParseLinkNode(i, end, column, result, literal, out var linkNext))
            {
                i = linkNext;
                continue;
            }

            // 7. 双等号高亮。
            if (c == '=' && i + 1 < end && _text[i + 1] == '='
                && TryParseHighlight(i, end, column, result, literal, out var highlightNext))
            {
                i = highlightNext;
                continue;
            }

            // 7'. 行内成对加号为下划线（表格单元格内的 ++ 已由表格解析器先行处理，标准 6.4/10.3）。
            // 特例：`+` 紧邻 `[[kbd:…]]` 时作为组合键的连接符，按字面输出（标准 7.3）。
            if (c == '+' && TryParseUnderline(i, end, column, result, literal, out var underlineNext))
            {
                i = underlineNext;
                continue;
            }

            // 上标 / 脚注：`^[` 开头为脚注，成对 `^…^` 为上标。
            if (c == '^' && TryParseCaret(i, end, column, result, literal, out var caretNext))
            {
                i = caretNext;
                continue;
            }

            // 8. 内联注释 `%%…%%`：仅在成对出现时触发，内容不进入渲染。
            if (c == '%' && i + 1 < end && _text[i + 1] == '%'
                && TryParseInlineComment(i, end, literal, out var commentNext))
            {
                i = commentNext;
                continue;
            }

            // 强调：三星（加粗斜体）→ 双星（加粗）→ 单星/单下划线（斜体）。
            if ((c == '*' || c == '_')
                && TryAppendEmphasis(i, end, c, column, result, literal, out var emphasisNext))
            {
                i = emphasisNext;
                continue;
            }

            // 日期字面量：`@` 前为词边界且后接固定位数日期时间文本。
            // 【COMP 不支持】不构造日期值，仅按字面保留（标准 6.2 / 11.2.2 字形回退）。
            if (c == '@' && TryParseDateLiteral(i, end, start, column, result, literal, out var dateNext))
            {
                i = dateNext;
                continue;
            }

            literal.Append(c);
            i++;
        }

        FlushLiteral(result, literal);
        return result;
    }

    /// <summary>
    /// 把 `[[…]]` 的方括号内文本切成「指令名 + 参数」。指令名与参数之间可用 `:` 或空白分隔
    /// （标准 9.3 写作 `[[contents depth=2]]`，7.3 / 7.5 写作 `[[kbd:Ctrl+K]]`）——
    /// 按**最先出现的分隔符**切分，两种写法因此等价。
    /// </summary>
    private static void SplitDirective(string inner, out string name, out string argument)
    {
        var trimmed = inner.Trim();

        var separator = -1;
        for (var index = 0; index < trimmed.Length; index++)
        {
            if (trimmed[index] == ':' || char.IsWhiteSpace(trimmed[index]))
            {
                separator = index;
                break;
            }
        }

        if (separator < 0)
        {
            name = trimmed;
            argument = string.Empty;
            return;
        }

        name = trimmed[..separator];
        var rest = trimmed[separator..].TrimStart();
        if (rest.StartsWith(':'))
        {
            rest = rest[1..];
        }

        argument = rest.Trim();
    }

    /// <summary>
    /// 切出 `[[output:ID display="…"]]` 的端口 ID 与显示属性：ID 是第一个空白之前的文本，
    /// 其余部分原样保留（本实现不解释显示样式，只保证回写时不丢）。
    /// </summary>
    private static (string PortId, string? Display) SplitOutputArgument(string argument)
    {
        var trimmed = argument.Trim();
        var split = 0;
        while (split < trimmed.Length && !char.IsWhiteSpace(trimmed[split]))
        {
            split++;
        }

        var portId = trimmed[..split];
        var display = trimmed[split..].Trim();
        return (portId, display.Length == 0 ? null : display);
    }

    /// <summary>
    /// 端口 ID 的合法性（15.2）：首字符为字母（含汉字），其后为字母、数字或下划线；
    /// 呈现计算变量时写 <c>$变量名</c>，<c>$</c> 之后同样按标识符校验。
    /// </summary>
    private static bool IsPortIdentifier(string portId)
    {
        var name = portId.Length > 1 && portId[0] == '$' ? portId[1..] : portId;
        if (name.Length == 0 || !char.IsLetter(name[0]))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>解析指令 `[[…]]`；配对指令会递归解析其包裹内容。</summary>
    private void ParseDirective(
        string inner,
        int column,
        int startIndex,
        int afterDirective,
        int end,
        List<PrtInline> result,
        StringBuilder literal,
        ref int i)
    {
        SplitDirective(inner, out var name, out var argument);

        var consumed = TryAppendDirectiveNode(name, argument, column, startIndex, afterDirective, end, result);
        if (consumed >= 0)
        {
            i = consumed;
            return;
        }

        // 未识别、参数非法或未闭合：诊断 + 按字面输出原文（降级，不丢内容）。
        ReportBadDirective(name, argument, column);
        literal.Append(_text[startIndex..afterDirective]);
        i = afterDirective;
    }

    /// <summary>
    /// 按指令名生成节点并入列；返回新的游标位置，<c>-1</c> 表示"不是可识别的有效指令"
    /// （由调用方走诊断与字面降级）。
    /// </summary>
    private int TryAppendDirectiveNode(
        string name,
        string argument,
        int column,
        int startIndex,
        int afterDirective,
        int end,
        List<PrtInline> result)
    {
        switch (name)
        {
            case "kbd":
            {
                var node = new KbdInline { Keys = argument.Trim(), Line = _line, Column = column };
                AppendInline(node, startIndex, afterDirective, result);
                return afterDirective;
            }

            case "contents":
            {
                AppendInline(BuildContentsInline(argument, column), startIndex, afterDirective, result);
                return afterDirective;
            }

            case "ref":
            {
                AppendInline(BuildRefInline(argument, column), startIndex, afterDirective, result);
                return afterDirective;
            }

            // Q19 确认项：`[[term:键]]` 作为 `{键}` 的等价别名。
            case "term":
            {
                AppendInline(BuildTermLinkInline(argument, column), startIndex, afterDirective, result);
                return afterDirective;
            }

            case "color" when ParsingHelpers.TryParseNamedColor(argument, out var color):
            {
                var node = new ColorInline { Color = color, Line = _line, Column = column };
                return AppendPairedInline("color", node, node.Children, startIndex, afterDirective, end, result);
            }

            case "bg" when ParsingHelpers.TryParseNamedColor(argument, out var bgColor):
            {
                var node = new BackgroundColorInline { Color = bgColor, Line = _line, Column = column };
                return AppendPairedInline("bg", node, node.Children, startIndex, afterDirective, end, result);
            }

            case "size" when ParsingHelpers.TryParseFontSize(argument, out var size):
            {
                var node = new SizeInline { Size = size, Line = _line, Column = column };
                return AppendPairedInline("size", node, node.Children, startIndex, afterDirective, end, result);
            }

            // 输出端口（标准 15.2）：启用计算时建端口节点，值由计算阶段回填到本位置；
            // 未启用计算时按 11.2 降级为 `output:ID` 原文，不产生求值，也不丢内容。
            case "output":
            {
                var (portId, display) = SplitOutputArgument(argument);
                if (!_options.EnableComputation)
                {
                    var literal = new LiteralInline("output:" + portId) { Line = _line, Column = column };
                    AppendInline(literal, startIndex, afterDirective, result);
                    ParsingHelpers.Report(
                        _diagnostics,
                        _options.Strict,
                        PrtDiagnosticCodes.Degradation,
                        $"`[[output:{portId}]]` 需要计算支持，已按 11.2 降级为 `output:{portId}`",
                        _line,
                        column);
                    return afterDirective;
                }

                if (!IsPortIdentifier(portId))
                {
                    ParsingHelpers.Report(
                        _diagnostics,
                        _options.Strict,
                        PrtDiagnosticCodes.ComputationPort,
                        $"`[[output:{portId}]]` 的 ID 必须以字母开头（呈现变量时写 `$变量名`），且只含字母、数字与下划线",
                        _line,
                        column);
                }

                var node = new OutputPortInline(portId) { Display = display, Line = _line, Column = column };
                AppendInline(node, startIndex, afterDirective, result);
                return afterDirective;
            }

            default:
                return -1;
        }
    }

    /// <summary>记录指令节点在源码中的区间并入列——指令分派里各分支的公共收尾。</summary>
    private static void AppendInline(PrtInline node, int startIndex, int afterDirective, List<PrtInline> result)
    {
        SetSpan(node, startIndex, afterDirective);
        result.Add(node);
    }

    /// <summary>
    /// 成对指令（`[[color:红]]…[[/color]]`）的公共收尾：解析内层区间 → 挂子节点 →
    /// 记录整段区间 → 入列。内层围栏缺失 / 未闭合时返回 <c>-1</c>，交调用方走诊断与字面降级。
    /// </summary>
    private int AppendPairedInline(
        string name,
        PrtInline node,
        List<PrtInline> children,
        int startIndex,
        int afterDirective,
        int end,
        List<PrtInline> result)
    {
        if (!TryParsePairedDirective(name, afterDirective, end, out var innerStart, out var innerEnd, out var closeEnd))
        {
            return -1;
        }

        children.AddRange(ParseRange(innerStart, innerEnd));
        SetSpan(node, startIndex, closeEnd);
        result.Add(node);
        return closeEnd;
    }

    /// <summary>`[[contents]]` 的载荷：`depth`（正整数）与 `mode=numbered`，缺省即全层级 / all。</summary>
    private ContentsInline BuildContentsInline(string argument, int column)
    {
        var parts = ParsingHelpers.ParseHeader(argument);
        var node = new ContentsInline { Line = _line, Column = column };
        if (parts.Parameters.TryGetValue("depth", out var depthText)
            && int.TryParse(depthText, out var depth) && depth > 0)
        {
            node.Depth = depth;
        }

        if (parts.Parameters.TryGetValue("mode", out var modeText)
            && modeText.Trim().Equals("numbered", StringComparison.OrdinalIgnoreCase))
        {
            node.Mode = "numbered";
        }

        return node;
    }

    /// <summary>`[[ref:目标|显示名]]` 的载荷拆分（显示名可省）。</summary>
    private RefInline BuildRefInline(string argument, int column)
    {
        var (target, display) = SplitKeyAndDisplay(argument);
        return new RefInline
        {
            TargetId = target.Trim(),
            DisplayText = string.IsNullOrEmpty(display) ? null : display.Trim(),
            Line = _line,
            Column = column,
        };
    }

    /// <summary>`[[term:键|显示名]]` 的载荷拆分（显示名可省）。</summary>
    private TermLinkInline BuildTermLinkInline(string argument, int column)
    {
        var (key, display) = SplitKeyAndDisplay(argument);
        return new TermLinkInline
        {
            Key = key.Trim(),
            DisplayText = string.IsNullOrEmpty(display) ? null : display.Trim(),
            Line = _line,
            Column = column,
        };
    }

    /// <summary>指令无法按语义处理时的诊断：非法颜色 / 非法字号 / 未知指令（标准 12.1、14.4）。</summary>
    private void ReportBadDirective(string name, string argument, int column)
    {
        switch (name)
        {
            case "color":
            case "bg":
                // 非法颜色：标准 12.1 规定颜色仅接受命名色。
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.InvalidColor,
                    $"非法颜色「{argument.Trim()}」，仅接受命名色（标准 12.1）",
                    _line,
                    column);
                break;

            case "size":
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.InvalidAttribute,
                    $"非法字号「{argument.Trim()}」，取值为 small/normal/large/xlarge",
                    _line,
                    column);
                break;

            default:
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.UnknownDirective,
                    $"未知指令「{name}」，已按纯文本降级",
                    _line,
                    column);
                break;
        }
    }

    /// <summary>查找配对指令 `[[/name]]`，返回其内部范围与结束偏移。</summary>
    private bool TryParsePairedDirective(
        string name,
        int from,
        int end,
        out int innerStart,
        out int innerEnd,
        out int closeEnd)
    {
        innerStart = 0;
        innerEnd = 0;
        closeEnd = 0;

        var marker = "[[/" + name + "]]";
        var index = _text.IndexOf(marker, from, StringComparison.Ordinal);
        if (index < 0 || index + marker.Length > end)
        {
            return false;
        }
        innerStart = from;
        innerEnd = index;
        closeEnd = index + marker.Length;
        return true;
    }

    /// <summary>
    /// 尝试解析强调标记，**返回节点而不入列**（入场顺序由调用方决定）。
    /// <para>
    /// 之所以不在这里 <c>result.Add</c>：强调标记之前的累积文字尚未冲刷，
    /// 若此处先入列，最终顺序会变成「强调在前、前置文字在后」——
    /// 渲染出来就是文字被挪到了标记之后。
    /// </para>
    /// </summary>
    private EmphasisInline? TryParseEmphasis(int index, int end, char marker, int column, out int consumed)
    {
        consumed = index;

        // 三星：加粗 + 斜体。
        if (marker == '*' && index + 2 < end && _text[index + 1] == '*' && _text[index + 2] == '*')
        {
            var close = _text.IndexOf("***", index + 3, StringComparison.Ordinal);
            if (close >= 0 && close < end && close > index + 3)
            {
                var node = new EmphasisInline { Bold = true, Italic = true, Line = _line, Column = column };
                node.Children.AddRange(ParseRange(index + 3, close));
                SetSpan(node, index, close + 3);
                consumed = close + 3;
                return node;
            }
        }

        // 双星：加粗。
        if (marker == '*' && index + 1 < end && _text[index + 1] == '*')
        {
            var close = _text.IndexOf("**", index + 2, StringComparison.Ordinal);
            if (close >= 0 && close < end && close > index + 2)
            {
                var node = new EmphasisInline { Bold = true, Line = _line, Column = column };
                node.Children.AddRange(ParseRange(index + 2, close));
                SetSpan(node, index, close + 2);
                consumed = close + 2;
                return node;
            }
        }

        // 单星或单下划线：斜体。
        var single = FindChar(marker, index + 1, end);
        if (single >= 0 && single > index + 1)
        {
            var node = new EmphasisInline { Italic = true, Line = _line, Column = column };
            node.Children.AddRange(ParseRange(index + 1, single));
            SetSpan(node, index, single + 1);
            consumed = single + 1;
            return node;
        }

        return null;
    }

    /// <summary>尝试解析链接 / 图片，**返回节点而不入列**（理由同 <see cref="TryParseEmphasis"/>）。</summary>
    private LinkInline? TryParseLink(int index, int end, bool isImage, int column, out int consumed)
    {
        consumed = index;
        var labelEnd = FindChar(']', index + 1, end);
        if (labelEnd < 0 || labelEnd + 1 >= end || _text[labelEnd + 1] != '(')
        {
            return null;
        }
        var urlEnd = FindChar(')', labelEnd + 2, end);
        if (urlEnd < 0)
        {
            return null;
        }

        var label = _text[(index + 1)..labelEnd];
        var url = _text[(labelEnd + 2)..urlEnd].Trim();

        consumed = urlEnd + 1;

        if (isImage)
        {
            var image = new LinkInline
            {
                IsImage = true,
                Alt = label,
                Url = url,
                Line = _line,
                Column = column,
            };
            // 图片的 `!` 前缀也是源码原样的一部分（主循环在 `!` 处调用本方法，index 指向 `[`）。
            SetSpan(image, index - 1, urlEnd + 1);
            return image;
        }

        var node = new LinkInline { Url = url, Line = _line, Column = column };
        node.Children.AddRange(ParseRange(index + 1, labelEnd));
        SetSpan(node, index, urlEnd + 1);
        return node;
    }

    /// <summary>查找下一个未被转义的指定字符。</summary>
    private int FindChar(char target, int from, int end)
    {
        for (var i = from; i < end; i++)
        {
            if (_text[i] == '\\')
            {
                i++;
                continue;
            }
            if (_text[i] == target)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>拆分「键 | 显示名」；兼容简写「键: 显示名」。</summary>
    private static (string Key, string? Display) SplitKeyAndDisplay(string inner)
    {
        var bar = inner.IndexOf('|', StringComparison.Ordinal);
        if (bar >= 0)
        {
            var key = inner[..bar].Trim();
            var display = inner[(bar + 1)..].Trim();
            return (key, display.Length == 0 ? null : display);
        }

        var colon = inner.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            var key = inner[..colon].Trim();
            var display = inner[(colon + 1)..].Trim();
            return (key, display.Length == 0 ? null : display);
        }

        return (inner.Trim(), null);
    }

    /// <summary>判断 `+` 之后是否紧跟键盘按键指令，若是则该 `+` 为组合键连接符。</summary>
    private bool IsKbdSeparatorAhead(int index, int end)
    {
        var from = index + 1;
        if (from + 5 > end)
        {
            return false;
        }
        return string.Compare(_text, from, "[[kbd", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private bool IsWordBoundaryBefore(int index, int start)
    {
        if (index <= start)
        {
            return true;
        }
        var prev = _text[index - 1];
        return char.IsWhiteSpace(prev) || char.IsPunctuation(prev) || char.IsSymbol(prev);
    }

    /// <summary>从 <paramref name="from"/> 起尝试匹配日期时间文本，返回匹配长度；0 表示不匹配。</summary>
    private int MatchDateShape(int from, int end)
    {
        // 依次尝试 19 / 16 / 10 三种长度（YYYY-MM-DD[THH:MM[:SS]]）。
        foreach (var length in new[] { 19, 16, 10 })
        {
            if (from + length > end)
            {
                continue;
            }
            var candidate = _text.Substring(from, length);
            if (ParsingHelpers.IsDateShape(candidate))
            {
                return length;
            }
        }
        return 0;
    }
}
