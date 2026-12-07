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
internal sealed partial class InlineParser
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
                case MathInline m: sb.Append('$').Append(m.Source).Append('$'); break;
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
}
