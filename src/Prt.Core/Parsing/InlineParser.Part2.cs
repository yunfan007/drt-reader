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

            case "math":
            {
                if (string.IsNullOrWhiteSpace(argument))
                {
                    return -1;
                }

                var node = new MathInline { Source = argument, Line = _line, Column = column };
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
}
