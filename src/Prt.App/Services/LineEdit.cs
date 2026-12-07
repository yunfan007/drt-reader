using System.Text;

namespace Prt.App.Services;

/// <summary>
/// 「这一行」的可视编辑：把光标所在行在「标题 / 列表 / 任务 / 引用 / 代码块 / 普通段落」之间切换，
/// 以及整行上下移动。纯文本换算，不接触控件，可被自检覆盖。
/// <para>
/// 一行的写法分两段，改角色时**只换中间那一段**：
/// </para>
/// <code>
///   容器前缀          角色标记      正文（逐字保留，含行内格式）
///   "  " / "&gt; " / "&gt; &gt; "    "# " / "- " / "1. " / "- [ ] "    "**粗**文字"
/// </code>
/// <para>
/// 容器前缀表示「这一行在哪儿」——引用块里的一行、缩进在列表条目下的一行。它必须原样保留：
/// 一旦丢掉，这一行就掉出引用块、跑回顶层，等于换个角色顺手改了文档结构。这是本类早先的缺陷，
/// 现在由自检 <c>块转换：行级形态保结构（容器前缀 / 行内格式）</c> 守着。
/// </para>
/// </summary>
internal static class LineEdit
{
    /// <summary>把光标所在行改写为目标形态；返回 null 表示无需改动。</summary>
    public static EditResult? Apply(string text, int caret, LineKind kind)
    {
        var (start, end) = PrtSnippets.LineBounds(text, caret);
        var line = text[start..end];
        var (container, body) = SplitLine(line);

        if (kind == LineKind.Code)
        {
            // 已是代码块的单行（以 ``` 起止）则再包一层没有意义——保持原样。
            if (body.StartsWith("```", StringComparison.Ordinal))
            {
                return null;
            }

            // 换行符随**文档**（不是 Environment.NewLine）：往 `\n` 文档里塞 `\r\n` 会留下混行尾，
            // 后续保存 / 比对 / 撤销都以源码为准（与 MoveLine、结构操作同一口径）。
            var newline = PrtSnippets.NewlineOf(text);

            // 围栏的每一行都要带容器前缀：引用块里的代码块是 `> ``` `，不带前缀等于把围栏丢到引用外面。
            var fenced = container + "```" + newline
                         + container + body + newline
                         + container + "```";
            var bodyStart = (container + "```" + newline + container).Length;
            return new EditResult(start, line.Length, fenced, start + bodyStart, body.Length);
        }

        var prefix = PrefixOf(kind, container);

        // 容器以 `>` 收尾（`>` 后面本来没空格）时补一个空格，免得拼出 `>- ` 这种别扭写法；
        // 解析器对 `>` 与 `> ` 一视同仁，补空格不改变语义。
        var separator = prefix.Length > 0 && container.EndsWith('>') ? " " : string.Empty;

        var rewritten = container + separator + prefix + body;
        if (string.Equals(rewritten, line, StringComparison.Ordinal))
        {
            return null;
        }

        return new EditResult(
            start,
            line.Length,
            rewritten,
            start + container.Length + separator.Length + prefix.Length,
            body.Length);
    }

    /// <summary>把光标所在行上移（delta &lt; 0）或下移（delta &gt; 0）一行；边界处返回 null。</summary>
    public static EditResult? MoveLine(string text, int caret, int delta)
    {
        if (delta == 0)
        {
            return null;
        }

        var (start, end) = PrtSnippets.LineBounds(text, caret);
        var line = text[start..end];
        var newline = PrtSnippets.NewlineOf(text);

        if (delta < 0)
        {
            // 与上一行交换（上一行存在时）。
            if (start == 0)
            {
                return null;
            }

            var previousEnd = start;
            var previousStart = previousEnd;
            while (previousStart > 0 && text[previousStart - 1] is not ('\r' or '\n'))
            {
                previousStart--;
            }

            var previousLine = text[previousStart..previousEnd];
            previousLine = previousLine.TrimEnd('\r', '\n');
            var separator = text[(previousStart + previousLine.Length)..start];

            var built = line + separator + previousLine;
            return new EditResult(previousStart, start - previousStart + line.Length, built,
                previousStart, line.Length);
        }

        // 下移：与下一行交换（下一行存在时）。
        var nextStart = end;
        while (nextStart < text.Length && text[nextStart] is '\r' or '\n')
        {
            nextStart++;
        }

        if (nextStart >= text.Length)
        {
            return null;
        }

        var nextEnd = nextStart;
        while (nextEnd < text.Length && text[nextEnd] is not ('\r' or '\n'))
        {
            nextEnd++;
        }

        var nextLine = text[nextStart..nextEnd];
        var separatorAfter = text[end..nextStart];

        var rebuilt = nextLine + separatorAfter + line;
        var caretOffset = nextLine.Length + separatorAfter.Length;
        return new EditResult(start, nextEnd - start, rebuilt, start + caretOffset, line.Length);
    }

    /// <summary>目标形态对应的行首标记。<paramref name="container"/> 已有引用前缀时，「引用行」不再叠一层。</summary>
    private static string PrefixOf(LineKind kind, string container) => kind switch
    {
        LineKind.Heading1 => "# ",
        LineKind.Heading2 => "## ",
        LineKind.Heading3 => "### ",
        LineKind.Heading4 => "#### ",
        LineKind.Heading5 => "##### ",
        LineKind.Heading6 => "###### ",
        LineKind.Bullet => "- ",
        LineKind.Ordered => "1. ",
        LineKind.Task => "- [ ] ",
        LineKind.Quote => container.Contains('>', StringComparison.Ordinal) ? string.Empty : "> ",
        _ => string.Empty,
    };

    /// <summary>
    /// 拆出一行的「容器前缀」与「正文」。
    /// <para>
    /// 容器前缀 ＝ 行首空白 ＋ 引用标记（可嵌套，如 <c>"&gt; &gt; "</c>）。
    /// 引用标记的消费方式与解析器 <c>ParseQuote</c> 完全一致（<c>&gt;</c> ＋ 至多一个空格），
    /// 这样「前缀该有多长」不会和解析器的口径分叉。
    /// </para>
    /// <para>正文 ＝ 去掉角色标记之后的整行原文，行内格式（<c>**粗**</c>、<c>[[color:红]]</c>…）逐字保留。</para>
    /// </summary>
    private static (string Container, string Body) SplitLine(string line)
    {
        var index = 0;
        while (index < line.Length && char.IsWhiteSpace(line[index]))
        {
            index++;
        }

        // 嵌套引用：`> > 甲` 的容器前缀是 `> > `。
        while (index < line.Length && line[index] == '>')
        {
            index++;
            if (index < line.Length && line[index] == ' ')
            {
                index++;
            }
            else
            {
                break;   // `>` 后面没空格：前缀到此为止（与解析器一致）
            }
        }

        var container = line[..index];
        return (container, StripRoleMarker(line[index..]));
    }

    /// <summary>剥掉**角色标记**（标题 / 任务 / 无序 / 有序）；容器前缀由 <see cref="SplitLine"/> 单独处理。</summary>
    private static string StripRoleMarker(string rest)
    {
        if (rest.Length == 0)
        {
            return rest;
        }

        // 标题：### 后跟空格
        var hashes = 0;
        while (hashes < rest.Length && rest[hashes] == '#')
        {
            hashes++;
        }

        if (hashes is >= 1 and <= 6 && hashes < rest.Length && rest[hashes] == ' ')
        {
            return rest[(hashes + 1)..].TrimStart();
        }

        // 任务项：- [ ] / - [x]
        if (rest.StartsWith("- [", StringComparison.Ordinal) && rest.Length > 4 && rest[4] == ']')
        {
            return rest[5..].TrimStart();
        }

        // 无序列表：- * + 后跟空格
        if (rest.Length > 1 && rest[0] is '-' or '*' or '+' && rest[1] == ' ')
        {
            return rest[2..].TrimStart();
        }

        // 有序列表：数字 + . 后跟空格
        var digits = 0;
        while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
        {
            digits++;
        }

        if (digits > 0 && digits + 1 < rest.Length && rest[digits] == '.' && rest[digits + 1] == ' ')
        {
            return rest[(digits + 2)..].TrimStart();
        }

        return rest;
    }
}
