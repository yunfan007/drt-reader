using System.Text;

namespace Prt.App.Services;

/// <summary>
/// 整块文本换算（纯函数，不接触控件）：源码栏与可视化模式**共用**的"整块操作"算术。
/// <para>
/// 为什么需要它：同一件事（整块缩进、整块删除、在某块之后插入）在两条入口上各写一遍，
/// 迟早分叉成"源码栏能做、预览里做不到"。这里把纯文本部分收成一处，
/// 两条入口只负责"算出区间 → 调这里 → 写回编辑器"，于是行为天然一致，而且可以脱离界面自检。
/// </para>
/// <para>
/// 本类只做**文本到文本**的换算（不含定位、不含写回、不含视图语义）；定位仍由调用方提供区间
/// （块的源码区间、整行区间）。这样它既能被源码栏的"整行"入口用，也能被预览的"整块"入口用。
/// </para>
/// </summary>
internal static class BlockEdit
{
    /// <summary>缩进单位（两个空格）：与标准里嵌套列表 / 容器内缩进的写法一致。</summary>
    private const string IndentUnit = "  ";

    /// <summary>
    /// 整块缩进 / 反缩进：对每个**非空行**加 / 去最多两个前导空格。
    /// <para>
    /// 空行保持原样（否则每次缩进都会留下尾随空白，既脏又会在往返比对里制造噪音）；
    /// 行尾风格（CRLF / LF）按传入文本自身的写法保持，不做统一改写。
    /// </para>
    /// </summary>
    public static string Indent(string blockSource, bool deeper)
    {
        ArgumentNullException.ThrowIfNull(blockSource);

        var separator = blockSource.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = blockSource.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var rebuilt = new StringBuilder(blockSource.Length + lines.Length * IndentUnit.Length);

        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                rebuilt.Append(separator);
            }

            var line = lines[i];
            if (line.Length == 0)
            {
                continue;
            }

            if (deeper)
            {
                rebuilt.Append(IndentUnit).Append(line);
            }
            else
            {
                var strip = line.StartsWith(IndentUnit, StringComparison.Ordinal) ? IndentUnit.Length
                    : line.StartsWith(' ') ? 1
                    : 0;
                rebuilt.Append(line[strip..]);
            }
        }

        return rebuilt.ToString();
    }

    /// <summary>
    /// 把"删除 [start, end)"扩成"整块连同分隔空行一起删掉"：
    /// 优先吃掉紧随其后的一个换行；本块在文末（后面没有换行）时改为吃掉前面的一个换行。
    /// <para>
    /// 不做这一步的话，每删一块就会在原地多留一行空行，删几块之后文档里全是空行。
    /// </para>
    /// </summary>
    public static (int Start, int End) WidenDeleteRange(string text, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(text);

        // 先吃掉块自身的行尾。
        var (afterFirst, consumedFirst) = ConsumeLineBreak(text, end);
        if (consumedFirst)
        {
            // 紧随其后的那一行若是空行（块与块之间的分隔空行），一并吃掉：
            // 否则每删一块都会在原地留下一行空行，删几块之后文档里全是空行。
            var (afterSecond, consumedSecond) = ConsumeLineBreak(text, afterFirst);
            return (start, consumedSecond ? afterSecond : afterFirst);
        }

        // 块在文末（后面没有换行）：改为吃掉前面的一个换行，保持文件仍以换行结尾。
        var (beforeFirst, _) = ConsumeLineBreakBackwards(text, start);
        return (beforeFirst, end);
    }

    /// <summary>若 <paramref name="index"/> 处是一个换行（CRLF 或 LF），返回跳过它之后的下标。</summary>
    private static (int Next, bool Consumed) ConsumeLineBreak(string text, int index)
    {
        if (index < text.Length && text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
        {
            return (index + 2, true);
        }

        if (index < text.Length && text[index] == '\n')
        {
            return (index + 1, true);
        }

        return (index, false);
    }

    /// <summary>若 <paramref name="index"/> 之前是一个换行，返回它起始处的下标。</summary>
    private static (int Start, bool Consumed) ConsumeLineBreakBackwards(string text, int index)
    {
        if (index <= 0 || text[index - 1] != '\n')
        {
            return (index, false);
        }

        var candidate = index - 1;
        if (candidate > 0 && text[candidate - 1] == '\r')
        {
            candidate--;
        }

        return (candidate, true);
    }

    /// <summary>
    /// 构造"在某块之后插入"的文本：分隔 + 目标行前缀（容器内必须带前缀，
    /// 否则新内容会掉出容器结构）+ 正文（去掉多余的尾随换行）。
    /// <para>
    /// <paramref name="paragraphBreak"/> = true 用**空行**分隔（顶层与围栏容器：空行正是段落边界）；
    /// false 只用一个换行——**引用块与列表**里必须这样：解析器遇到空行即停止收集该容器的续行，
    /// 用空行会把新内容挤到容器外面（引用被拆成两段、列表被截断）。
    /// </para>
    /// </summary>
    public static string BuildInsertion(string body, string lineSeparator, string prefix, bool paragraphBreak = true)
    {
        ArgumentNullException.ThrowIfNull(body);

        var normalized = body.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
        return paragraphBreak
            ? lineSeparator + lineSeparator + prefix + normalized
            : lineSeparator + prefix + normalized;
    }
}
