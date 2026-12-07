using System.Text;
using Prt.Core.Parsing;
using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>
/// 块头行（`::: kind k=v …`）的**最小改写器**：属性面板提交时用它改写块头。
/// </summary>
/// <remarks>
/// 三条约束，均与解析器 <see cref="ParsingHelpers.ParseHeader"/> 严格对齐：
/// <list type="number">
/// <item>
/// <b>参数必须在前。</b> 解析器一旦遇到非法名（例如中文自由文本标题）就把余下全部当作自由文本
/// 并**停止解析**，所以新增参数要插在自由文本**之前**，不能简单地追加到行尾——
/// 追加到行尾会被当成自由文本的一部分，属性「看似写了却没生效」。
/// </item>
/// <item>
/// <b>未提及的参数逐字保留</b>（含原有引号风格与空格）。改一个属性不该动整行，
/// 更不该改动块体——这正是本类只做区间替换、不重新拼装整行的原因。
/// </item>
/// <item>
/// <b>写回后必须能回读</b>：改写结果会再扫一遍，确认每个意图都真的生效，否则拒绝。
/// </item>
/// </list>
/// </remarks>
public static class BlockHeaderWriter
{
    /// <summary>块头行里识别出的一段参数（值参数或裸标志）。</summary>
    /// <param name="Name">参数名。</param>
    /// <param name="Value">解析出的值文本（裸标志为空串）。</param>
    /// <param name="Start">片段起始（含前导空白，删除时一并删掉以免留下双空格）。</param>
    /// <param name="NameStart">名称起始（前导空白即 `[Start, NameStart)`）。</param>
    /// <param name="End">片段结束。</param>
    /// <param name="ValueStart">值文本起始。</param>
    /// <param name="ValueEnd">值文本结束。</param>
    /// <param name="Quoted">值是否由双引号包裹。</param>
    /// <param name="IsFlag">是否裸标志（无 `=`）。</param>
    private readonly record struct Segment(
        string Name,
        string Value,
        int Start,
        int NameStart,
        int End,
        int ValueStart,
        int ValueEnd,
        bool Quoted,
        bool IsFlag);

    /// <summary>块头行的一次扫描结果。</summary>
    private sealed class HeaderScan
    {
        public List<Segment> Segments { get; } = new();

        /// <summary>自由文本段的起始下标；-1 表示整行都是参数。</summary>
        public int FreeTextStart { get; set; } = -1;

        /// <summary>类型名结束的下标（整段替换块头正文时用来保留 `:::` 与类型名）。</summary>
        public int TypeEnd { get; set; }
    }

    /// <summary>
    /// 按改写意图生成新的块头行。
    /// <para>失败时返回 false 并给出原因，<paramref name="result"/> 保持为原行——调用方据此拒绝写回。</para>
    /// </summary>
    public static bool TryApply(
        string line,
        IReadOnlyList<HeaderUpdate> updates,
        out string result,
        out string reason)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(updates);

        result = line;
        reason = string.Empty;

        if (updates.Count == 0)
        {
            return true;
        }

        foreach (var update in updates)
        {
            if (string.IsNullOrWhiteSpace(update.Name))
            {
                reason = "属性名为空";
                return false;
            }

            if (update.Value is not { } value)
            {
                continue;
            }

            if (value.Contains('\n', StringComparison.Ordinal) || value.Contains('\r', StringComparison.Ordinal))
            {
                reason = "属性值不能包含换行";
                return false;
            }

            if (value.Contains('"', StringComparison.Ordinal))
            {
                // 解析器不接受转义引号（读到下一个 `"` 为止），含引号的值无法在块头安全表达。
                reason = "属性值不能包含英文双引号（块头参数不支持转义引号）";
                return false;
            }
        }

        if (!TryScan(line, out var scan))
        {
            reason = "该行不是可改写的块头行（缺少 `:::` 与类型名）";
            return false;
        }

        var edits = new List<(int Start, int End, string Text)>();
        var additions = new List<string>();

        foreach (var update in updates)
        {
            if (TryFind(scan.Segments, update.Name, out var segment))
            {
                if (update.Value is null)
                {
                    edits.Add((segment.Start, segment.End, string.Empty));
                }
                else if (update.AsBareFlag)
                {
                    // 值参数改写成裸标志：**保留原前导空白**，否则会与前一参数黏连
                    // （`id="x" toc="true"` → `id="x"toc`）。
                    var leading = line[segment.Start..segment.NameStart];
                    edits.Add((segment.Start, segment.End, leading + update.Name));
                }
                else
                {
                    // 值区间只覆盖引号**之内**的文本，原有引号会原样留在行上。
                    edits.Add((segment.ValueStart, segment.ValueEnd, RenderExistingValue(update.Value, segment.Quoted)));
                }

                continue;
            }

            if (update.Value is null)
            {
                // 本就不存在：删除是空操作。
                continue;
            }

            additions.Add(update.AsBareFlag
                ? update.Name
                : update.Name + "=" + RenderNewValue(update.Value));
        }

        var builder = new StringBuilder(line);

        // 自后向前应用：靠前的替换不会让靠后的区间偏移失效。
        foreach (var (start, end, text) in edits.OrderByDescending(edit => edit.Start))
        {
            builder.Remove(start, end - start);
            builder.Insert(start, text);
        }

        if (additions.Count > 0)
        {
            // 参数必须落在自由文本之前（见类型注释约束 1）。
            var insertAt = scan.FreeTextStart >= 0 ? scan.FreeTextStart : builder.Length;
            insertAt = Math.Min(insertAt, builder.Length);

            var payload = string.Join(" ", additions);
            if (insertAt > 0 && !char.IsWhiteSpace(builder[insertAt - 1]))
            {
                payload = " " + payload;
            }

            if (insertAt < builder.Length && !char.IsWhiteSpace(builder[insertAt]))
            {
                payload += " ";
            }

            builder.Insert(insertAt, payload);
        }

        var candidate = builder.ToString();

        if (!Verify(candidate, updates, out reason))
        {
            return false;
        }

        result = candidate;
        return true;
    }

    /// <summary>
    /// 探查块头行：是否带自由文本、已有哪些参数名。
    /// <para>
    /// 属性面板据此决定「标题」该落在哪里——解析器取标题时**自由文本优先**于 `title=` 参数，
    /// 所以已有自由文本时只能改写自由文本，另加 `title=` 参数会「改了却不变」。
    /// </para>
    /// </summary>
    public static bool TryInspect(string line, out bool hasFreeText, out IReadOnlyList<string> parameterNames)
    {
        ArgumentNullException.ThrowIfNull(line);

        hasFreeText = false;
        parameterNames = Array.Empty<string>();

        if (!TryScan(line, out var scan))
        {
            return false;
        }

        hasFreeText = scan.FreeTextStart >= 0;

        var names = new List<string>(scan.Segments.Count);
        foreach (var segment in scan.Segments)
        {
            names.Add(segment.Name);
        }

        parameterNames = names;
        return true;
    }

    /// <summary>
    /// 探查块头行（P0.1 起优先问**解析器产出的区间元数据**）：行号与行文本都对得上就用元数据回答
    /// "有没有自由文本、有哪些参数"；该块没有元数据（或带容器前缀、下标口径不同源）时回退到现场扫描
    /// （<see cref="TryInspect(string, out bool, out IReadOnlyList{string})"/>）。
    /// <para>
    /// 写回本身仍是**整行替换**（<see cref="TryApply"/>）：元数据只回答"有什么"，
    /// 改写仍按既有扫描定位片段，语义不变。
    /// </para>
    /// </summary>
    public static bool TryInspect(
        PrtBlock block,
        string line,
        out bool hasFreeText,
        out IReadOnlyList<string> parameterNames)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(line);

        if (block.BlockHeader is { } header && header.Line == block.Line && header.Matches(line))
        {
            hasFreeText = header.FreeText is { ValueLength: > 0 };

            var names = new List<string>(header.Parameters.Count);
            foreach (var parameter in header.Parameters)
            {
                names.Add(parameter.Name);
            }

            parameterNames = names;
            return true;
        }

        return TryInspect(line, out hasFreeText, out parameterNames);
    }

    /// <summary>替换块头行尾部的自由文本（`::: section 我的标题` 这种标题写法）。</summary>
    public static bool TryReplaceFreeText(string line, string text, out string result, out string reason)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(text);

        result = line;
        reason = string.Empty;

        if (text.Contains('\n', StringComparison.Ordinal) || text.Contains('\r', StringComparison.Ordinal))
        {
            reason = "标题不能包含换行";
            return false;
        }

        if (!TryScan(line, out var scan))
        {
            reason = "该行不是可改写的块头行（缺少 `:::` 与类型名）";
            return false;
        }

        if (scan.FreeTextStart < 0)
        {
            reason = "该块头没有自由文本标题";
            return false;
        }

        var builder = new StringBuilder(line);
        builder.Remove(scan.FreeTextStart, builder.Length - scan.FreeTextStart);
        builder.Insert(scan.FreeTextStart, text);

        // 标题被清空时会留下分隔用的尾随空白，一并去掉。
        result = builder.ToString().TrimEnd();
        return true;
    }

    /// <summary>
    /// 替换块头行**类型名之后的全部内容**（参数与自由文本一起换）。
    /// <para>
    /// 计算块（`::: set 分数 = 85` / `::: if 条件` / `::: loop 次数`）的首行"参数"其实是任意表达式，
    /// 拆成单个 `k="v"` 参数既不合法也不必要——整段替换才是对的：
    /// 保留 `:::`、类型名与行首前缀（引用里的 `&gt; `），只换后面那截。
    /// </para>
    /// </summary>
    public static bool TryReplaceHeaderBody(string line, string body, out string result, out string reason)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(body);

        result = line;
        reason = string.Empty;

        if (body.Contains('\n', StringComparison.Ordinal) || body.Contains('\r', StringComparison.Ordinal))
        {
            reason = "块头参数不能包含换行";
            return false;
        }

        if (!TryScan(line, out var scan))
        {
            reason = "该行不是可改写的块头行（缺少 `:::` 与类型名）";
            return false;
        }

        var keep = scan.TypeEnd;
        while (keep < line.Length && char.IsWhiteSpace(line[keep]))
        {
            keep++;
        }

        var trimmed = body.Trim();
        var rebuilt = trimmed.Length == 0
            ? line[..scan.TypeEnd].TrimEnd()
            : line[..keep] + trimmed;

        result = rebuilt;
        return true;
    }

    /// <summary>回读校验：改写结果重新扫描后，每个意图都必须真的生效。</summary>
    private static bool Verify(string line, IReadOnlyList<HeaderUpdate> updates, out string reason)
    {
        reason = string.Empty;

        if (!TryScan(line, out var scan))
        {
            reason = "改写后无法再解析该块头行";
            return false;
        }

        foreach (var update in updates)
        {
            var exists = TryFind(scan.Segments, update.Name, out var segment);

            if (update.Value is null)
            {
                if (exists)
                {
                    reason = "参数「" + update.Name + "」未能删除";
                    return false;
                }

                continue;
            }

            if (!exists)
            {
                reason = "参数「" + update.Name + "」未能写入（可能落在了自由文本之后）";
                return false;
            }

            if (update.AsBareFlag)
            {
                continue;
            }

            if (!string.Equals(segment.Value, update.Value, StringComparison.Ordinal))
            {
                reason = "参数「" + update.Name + "」写回后的值与预期不符（实际为「" + segment.Value + "」）";
                return false;
            }
        }

        return true;
    }

    /// <summary>按名称查找一段参数（大小写不敏感，与解析器一致）。</summary>
    private static bool TryFind(List<Segment> segments, string name, out Segment found)
    {
        foreach (var segment in segments)
        {
            if (string.Equals(segment.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                found = segment;
                return true;
            }
        }

        found = default;
        return false;
    }

    /// <summary>新增参数的写法：一律带引号（与源码里既有参数的风格一致，也不受值里空白影响）。</summary>
    private static string RenderNewValue(string value) => "\"" + value + "\"";

    /// <summary>
    /// 替换既有参数值区间时的写法。
    /// <para>
    /// 值区间只覆盖引号**之内**的文本，原有引号仍在行上，因此这里写裸文本即可——
    /// 再包一层引号会写成 <c>k=""v""</c>（解析器读到的是空值）。只有「原本无引号却又含空白」的值
    /// 才需要补上引号。
    /// </para>
    /// </summary>
    private static string RenderExistingValue(string value, bool alreadyQuoted)
    {
        if (alreadyQuoted || (value.Length > 0 && !value.Any(char.IsWhiteSpace)))
        {
            return value;
        }

        return "\"" + value + "\"";
    }

    /// <summary>跳过行内空白，返回新的游标位置。</summary>
    private static int SkipSpaces(string line, int cursor)
    {
        while (cursor < line.Length && char.IsWhiteSpace(line[cursor]))
        {
            cursor++;
        }

        return cursor;
    }

    /// <summary>
    /// 扫描块头行的 `:::` 前缀与类型名：成功时把游标推进到类型名之后，并记下类型名结束位置。
    /// `:::` 之后没有类型名（`::: end` 或空行）不算块头，返回 false。
    /// </summary>
    private static bool TryScanTypeName(string line, HeaderScan scan, out int cursor)
    {
        cursor = SkipSpaces(line, 0);

        if (cursor + 3 > line.Length
            || line[cursor] != ':'
            || line[cursor + 1] != ':'
            || line[cursor + 2] != ':')
        {
            return false;
        }

        cursor = SkipSpaces(line, cursor + 3);

        var typeNameStart = cursor;
        while (cursor < line.Length && ParsingHelpers.IsNameChar(line[cursor]))
        {
            cursor++;
        }

        if (cursor == typeNameStart)
        {
            return false;
        }

        scan.TypeEnd = cursor;
        return true;
    }

    /// <summary>扫描块头行：`:::` + 类型名 + 参数段 + 自由文本段（与解析器同一套名称判定）。</summary>
    private static bool TryScan(string line, out HeaderScan scan)
    {
        scan = new HeaderScan();

        if (!TryScanTypeName(line, scan, out var cursor))
        {
            return false;
        }

        while (cursor < line.Length)
        {
            var leadingStart = cursor;
            cursor = SkipSpaces(line, cursor);

            if (cursor >= line.Length)
            {
                break;
            }

            var tokenStart = cursor;
            while (cursor < line.Length && ParsingHelpers.IsNameChar(line[cursor]))
            {
                cursor++;
            }

            var name = line[tokenStart..cursor];

            if (cursor < line.Length && line[cursor] == '=')
            {
                if (!ParsingHelpers.IsValidName(name))
                {
                    scan.FreeTextStart = tokenStart;
                    return true;
                }

                cursor++;
                int valueStart;
                int valueEnd;
                var quoted = false;
                if (cursor < line.Length && line[cursor] == '"')
                {
                    quoted = true;
                    cursor++;
                    valueStart = cursor;
                    while (cursor < line.Length && line[cursor] != '"')
                    {
                        cursor++;
                    }

                    valueEnd = cursor;
                    if (cursor < line.Length)
                    {
                        cursor++;   // 跳过结尾引号
                    }
                }
                else
                {
                    valueStart = cursor;
                    while (cursor < line.Length && !char.IsWhiteSpace(line[cursor]))
                    {
                        cursor++;
                    }

                    valueEnd = cursor;
                }

                scan.Segments.Add(new Segment(
                    name,
                    line[valueStart..valueEnd],
                    leadingStart,
                    tokenStart,
                    cursor,
                    valueStart,
                    valueEnd,
                    quoted,
                    IsFlag: false));
                continue;
            }

            if (name.Length > 0 && ParsingHelpers.IsValidName(name))
            {
                scan.Segments.Add(new Segment(
                    name,
                    string.Empty,
                    leadingStart,
                    tokenStart,
                    cursor,
                    cursor,
                    cursor,
                    Quoted: false,
                    IsFlag: true));
                continue;
            }

            // 非法名：与解析器一致，余下整体视为自由文本并停止解析。
            scan.FreeTextStart = tokenStart;
            return true;
        }

        return true;
    }
}
