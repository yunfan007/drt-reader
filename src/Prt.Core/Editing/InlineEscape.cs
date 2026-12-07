using System.Text;

namespace Prt.Core.Editing;

/// <summary>
/// PRT 行内字面量的转义规则（《PRT 标准》6.3），与 <c>InlineParser</c> 的转义分支严格互逆。
/// <para>
/// 解析侧规则（据 <c>ParsingHelpers.ReservedSymbols</c> 与 <c>InlineParser.ParseRange</c> 第 1 步）：
/// <c>\\</c> → <c>\</c>；<c>\&lt;保留符号&gt;</c> → 该符号本身；
/// <c>\&lt;非保留符号&gt;</c> → 字面反斜杠 + 该符号（**原样保留**，因此非保留符号不可转义）。
/// </para>
/// <para>
/// 推论：只有保留符号可以被安全转义。非保留符号（<c>-</c>、<c>&gt;</c>、反引号、数字、<c>.</c>、<c>/</c>）
/// 一旦落在行首并构成块结构（如 <c>- </c> 列表、<c>&gt; </c> 引用、<c>//</c> 注释、<c>```</c> 代码围栏），
/// 就**无法用转义表达**。
/// </para>
/// <para>
/// <b>已定口径（2026-09-30，口径 B）</b>：**不**扩展标准 6.2 的保留符号表，因此这些位置一律
/// 走"降级或拒绝"两条路——行首标记（<c>//</c> / <c>- </c> / <c>&gt; </c> / <c>数字. </c>）由
/// <see cref="InlineMarkupWriter"/> 降级成**行内代码**保住字面写法并提示；反引号族
/// （行首三连围栏、正文成对反引号）连降级都不行（行内代码里不能再放反引号），
/// 只能拒绝 + 说明原因 + 一键「编辑此块源码」。
/// 改这里之前请先改标准：这不是实现偷懒，而是标准里就没有这些字符的字面写法。
/// </para>
/// </summary>
public static class InlineEscape
{
    // 最小转义集＝「能单独构成成对标记的字符」，另加两个『仅在行首生效』的块级元字符：
    //   · '#'：行首的 '#' 会被块级解析为标题；
    //   · '|'：行首的 '|' 会被块级解析为管道表。
    // 二者都是保留符号，转义可逆，故一并纳入最小集，确保写回后块身份不变。
    private const string MinimalMarkers = "*_~+^=[]{}%#|";

    /// <summary>按指定强度转义一段字面文本。</summary>
    public static string Escape(string text, EscapeMode mode)
    {
        ArgumentNullException.ThrowIfNull(text);

        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (NeedsEscape(c, mode))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>该字符在该强度下是否需要转义。</summary>
    public static bool NeedsEscape(char c, EscapeMode mode)
    {
        // 反斜杠在任何强度下都必须转义，否则会吞掉后一个字符。
        if (c == '\\')
        {
            return true;
        }

        return mode == EscapeMode.Aggressive
            ? IsReservedSymbol(c)
            : MinimalMarkers.Contains(c, StringComparison.Ordinal);
    }

    /// <summary>是否为 PRT 保留符号（与 <c>ParsingHelpers.ReservedSymbols</c> 一致）。</summary>
    private static bool IsReservedSymbol(char c) => c switch
    {
        '*' or '_' or '~' or '+' or '^' or '=' or '#' or '%' or '|' or '@' or '\\' => true,
        '{' or '}' or '[' or ']' or '(' or ')' or '!' or ':' => true,
        _ => false,
    };

    /// <summary>
    /// 校验一段**已转义**的行文本不会构成块结构。
    /// <para>
    /// <paramref name="blockParsed"/> 为 <c>false</c> 表示这一行**不会**被块级解析
    /// （表格单元格、列表项正文的第 1 行只走行内解析）：此时行首的 <c>- </c>、<c>&gt; </c>、<c>//</c>、
    /// 反引号围栏都只是普通文字，没有语法含义——**不该拒绝写回**。
    /// 这是 P1「行首守卫改为上下文判定」的落点：守卫只对**真会被解析成结构与注释**的位置生效。
    /// </para>
    /// <para>
    /// 返回 false 表示该内容无法用 PRT 行内语法安全表达（如 <c>//</c>、<c>- </c>、<c>&gt; </c>、
    /// 反引号围栏或 <c>1. </c> 落在**块级**行首）。此时调用方必须放弃写回并提示用户，
    /// 而不是把内容写成别的结构。
    /// </para>
    /// <para>
    /// <paramref name="mode"/> 只影响 <c>:::</c>：它在最小转义下不转义冒号、会撞上围栏语法，
    /// 升级到全量转义（转义 <c>:</c>）后即可安全表达。
    /// </para>
    /// </summary>
    public static bool TryValidateLineStart(string lineText, EscapeMode mode, bool blockParsed, out string reason)
    {
        ArgumentNullException.ThrowIfNull(lineText);

        reason = string.Empty;
        if (!blockParsed)
        {
            // 行内解析上下文：行首标记不触发任何块级语义，无需转义、也不该拒绝。
            return true;
        }

        var trimmed = lineText.TrimStart(' ');
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (trimmed.StartsWith(":::", StringComparison.Ordinal))
        {
            if (mode == EscapeMode.Aggressive)
            {
                return true;
            }

            reason = "行首的 `:::` 是围栏块标记，需转义冒号（将自动升级转义强度）";
            return false;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            reason = "行首的 `//` 是行注释标记，PRT 没有它的字面写法（`/` 不是保留符号、缩进也不改变语义）";
            return false;
        }

        // 反引号不在保留符号表内，无法转义；`~~~` 则可经 `~` 转义规避，故只拦反引号。
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            reason = "行首的三连围栏是代码块标记，PRT 没有它的字面写法（反引号不是保留符号）";
            return false;
        }

        if (trimmed.StartsWith("> ", StringComparison.Ordinal) || trimmed.Equals(">", StringComparison.Ordinal))
        {
            reason = "行首的 `>` 是引用块标记，PRT 没有它的字面写法（`>` 不是保留符号）";
            return false;
        }

        if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("---", StringComparison.Ordinal))
        {
            reason = "行首的 `-` 是列表 / 分隔线标记，PRT 没有它的字面写法（`-` 不是保留符号；"
                     + "缩进也不是规避手段：4 空格以上会被解析成缩进代码块）";
            return false;
        }

        if (StartsWithOrderedListMarker(trimmed))
        {
            reason = "行首的 `数字. ` 是有序列表标记，PRT 没有它的字面写法（`.` 不是保留符号）";
            return false;
        }

        return true;
    }

    /// <summary>保持原有语义的重载：该行会被块级解析（顶层段落、容器内段落等）。</summary>
    public static bool TryValidateLineStart(string lineText, EscapeMode mode, out string reason)
        => TryValidateLineStart(lineText, mode, blockParsed: true, out reason);

    /// <summary>判断是否以「数字 + 点 + 空白」开头（有序列表标记）。</summary>
    private static bool StartsWithOrderedListMarker(string trimmed)
    {
        var index = 0;
        while (index < trimmed.Length && char.IsAsciiDigit(trimmed[index]))
        {
            index++;
        }

        return index > 0
               && index + 1 < trimmed.Length
               && trimmed[index] == '.'
               && char.IsWhiteSpace(trimmed[index + 1]);
    }
}
