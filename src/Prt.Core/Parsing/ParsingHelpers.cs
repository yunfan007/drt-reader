using System.Text;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 解析辅助工具：围栏识别、参数解析、保留符号与转义、受控取值解析。
/// 对应《PRT 标准》6.2（保留符号）、6.3（转义）、8.1（围栏语法）、12.1（受控取值）。
/// </summary>
internal static partial class ParsingHelpers
{
    /// <summary>
    /// 保留符号集合（标准 6.2）。出现在 `\` 之后时按字面输出，不触发标记。
    /// 说明：标准 6.2 的保留符号表中含 `==`、`{{ }}`、`[[ ]]`、`:::`、`##`、`%%` 等
    /// 多字符记号，其组成字符同样计入可转义集合。
    /// </summary>
    public static readonly HashSet<char> ReservedSymbols = new()
    {
        '*', '_', '~', '+', '^', '=', '#', '%', '|', '@', '\\',
        '{', '}', '[', ']', '(', ')', '!', ':',
    };

    /// <summary>行首前导空白上限（标准 6.4「行首」定义：前导空格不超过 3 个）。</summary>
    public const int MaxIndentForLineStart = 3;

    /// <summary>去掉前导空白并判断是否可视为「行首」。</summary>
    public static bool IsLineStart(string line, out string trimmed, out int indent)
    {
        indent = 0;
        while (indent < line.Length && line[indent] == ' ')
        {
            indent++;
        }
        trimmed = line[indent..];
        return indent <= MaxIndentForLineStart;
    }

    /// <summary>解析结果：围栏行信息。</summary>
    public readonly struct FenceLine
    {
        public FenceLine(
            bool isFence,
            bool isEnd,
            string? typeName,
            string header,
            bool isBare = false,
            BlockHeaderSpan? headerSpan = null)
        {
            IsFence = isFence;
            IsEnd = isEnd;
            TypeName = typeName;
            Header = header;
            IsBare = isBare;
            HeaderSpan = headerSpan;
        }

        /// <summary>是否为围栏行。</summary>
        public bool IsFence { get; }

        /// <summary>是否为结束行（`:::` / `::: end` / `::: end 类型`）。</summary>
        public bool IsEnd { get; }

        /// <summary>起始行的类型名；结束行在给出类型名时同样填充。</summary>
        public string? TypeName { get; }

        /// <summary>起始行类型名之后的头部文本（含参数与自由文本）。</summary>
        public string Header { get; }

        /// <summary>
        /// 是否为「裸结束行」`:::`（无 `end` 关键字、无类型名）。
        /// 用于 9.1 节 `meta` 等结构块内「`:::` 作为可选分隔行、可留可删」的约定。
        /// </summary>
        public bool IsBare { get; }

        /// <summary>
        /// 块头区间元数据（仅起始行有；结束行与普通行为 <c>null</c>）。
        /// <para>
        /// 区间口径为**行内下标**，行号由块解析器挂到块上时回填（见 <see cref="WithHeaderLine"/>）。
        /// </para>
        /// </summary>
        public BlockHeaderSpan? HeaderSpan { get; }
    }

    /// <summary>
    /// 识别围栏行（标准 8.1）。仅当行首（前导空白不超过 3 个）出现连续三个冒号时触发。
    /// <para>
    /// 起始行还会**顺手**算出块头区间元数据（映射层唯一的捕获点）：opener 只有这一个漏斗，
    /// 各块解析器不必也不该各自再扫一遍。
    /// </para>
    /// </summary>
    public static FenceLine ParseFenceLine(string line)
    {
        if (!IsLineStart(line, out var trimmed, out _))
        {
            return new FenceLine(false, false, null, string.Empty);
        }
        if (!trimmed.StartsWith(":::", StringComparison.Ordinal))
        {
            return new FenceLine(false, false, null, string.Empty);
        }

        var rest = trimmed[3..].Trim();
        if (rest.Length == 0)
        {
            // 单独的 `:::`：通用结束行（闭合最近一个未闭合围栏）。
            return new FenceLine(true, true, null, string.Empty, isBare: true);
        }

        // `::: end` 或 `::: end 类型名`
        if (rest == "end" || rest.StartsWith("end ", StringComparison.Ordinal))
        {
            var typeName = rest.Length == 3 ? null : rest[4..].Trim();
            return new FenceLine(true, true, typeName?.Length == 0 ? null : typeName, string.Empty);
        }

        // 起始行：第一个空白分隔的词为类型名，其余为头部。
        // 类型名 / 头部的**文本**仍按上面这几行原有口径切；区间元数据另由 TryScanHeaderSpan
        // 走一遍同一行（多走一遍是为了让"解析语义零变化"这件事不依赖新代码的等价性）。
        var spaceIndex = IndexOfWhitespace(rest);
        var headerSpan = TryScanHeaderSpan(line, out var span) ? span : null;
        if (spaceIndex < 0)
        {
            return new FenceLine(true, false, rest, string.Empty, headerSpan: headerSpan);
        }
        return new FenceLine(true, false, rest[..spaceIndex], rest[spaceIndex..].Trim(), headerSpan: headerSpan);
    }

    /// <summary>
    /// 把围栏行算出的区间元数据挂到块上（行号在此回填）。
    /// <para>区间一律**行内下标**：换算成整篇绝对下标只在读取侧做一处，避免两套口径混用。</para>
    /// </summary>
    public static BlockHeaderSpan? WithHeaderLine(BlockHeaderSpan? span, int line)
    {
        if (span is not null)
        {
            span.Line = line;
        }

        return span;
    }

    /// <summary>
    /// 扫描块头行，产出**行内下标**口径的区间元数据：参数名区间、取值区间、自由文本区间。
    /// <para>
    /// 与 <see cref="ParseHeader"/> 同一套名称判定与取值规则（同一份代码路径的两种产出：
    /// 那边给值，这边给值在**哪一段**），因此"元数据切出来的文本"与"解析器认定的值"同源。
    /// </para>
    /// <para>
    /// 与解析器的一处**有意**差异：双引号未闭合时解析器仍会取到行尾当值，而这里不猜位置——
    /// 该参数记成 <see cref="BlockHeaderParameter.IsUnterminated"/>，读取侧据此给出可读原因。
    /// </para>
    /// </summary>
    /// <returns>该行是围栏起始行（含"只有类型名、没有头部"）时为 true。</returns>
    public static bool TryScanHeaderSpan(string line, out BlockHeaderSpan? span)
    {
        ArgumentNullException.ThrowIfNull(line);

        span = null;

        if (!IsLineStart(line, out var trimmed, out var indent)
            || !trimmed.StartsWith(":::", StringComparison.Ordinal))
        {
            return false;
        }

        var afterColons = trimmed[3..];
        var restStart = indent + 3 + LeadingWhitespace(afterColons);
        var rest = afterColons.Trim();
        if (rest.Length == 0 || rest == "end" || rest.StartsWith("end ", StringComparison.Ordinal))
        {
            // 裸结束行 / `::: end [类型]`：不是起始行，没有块头参数。
            return false;
        }

        var spaceIndex = IndexOfWhitespace(rest);
        if (spaceIndex < 0)
        {
            // `::: 类型名`：没有头部，也就没有参数与自由文本。
            span = new BlockHeaderSpan();
            return true;
        }

        var tail = rest[spaceIndex..];
        var headerStart = restStart + spaceIndex + LeadingWhitespace(tail);
        span = ScanParameters(tail.TrimStart(), headerStart);
        return true;
    }

    /// <summary>统计前导空白字符个数。</summary>
    private static int LeadingWhitespace(string text) => text.Length - text.TrimStart().Length;

    /// <summary>
    /// 逐个扫描 `name=value` 与裸标志（无 `=` 的 token），并记录各自的名 / 值区间；
    /// 遇到非法名（例如中文自由文本标题）后，余下部分整体作为**自由文本**并停止解析——
    /// 与 <see cref="ParseHeader"/> 的分支顺序逐条对应。
    /// </summary>
    private static BlockHeaderSpan ScanParameters(string header, int headerStart)
    {
        var parameters = new List<BlockHeaderParameter>();
        BlockHeaderParameter? freeText = null;
        var pos = 0;

        while (pos < header.Length)
        {
            while (pos < header.Length && char.IsWhiteSpace(header[pos]))
            {
                pos++;
            }
            if (pos >= header.Length)
            {
                break;
            }

            var nameStart = pos;
            while (pos < header.Length && IsNameChar(header[pos]))
            {
                pos++;
            }
            var name = header[nameStart..pos];

            // 标志参数：其后不是 `=`，且名称合法。
            if (pos >= header.Length || header[pos] != '=')
            {
                if (name.Length > 0 && IsValidName(name))
                {
                    parameters.Add(Flag(headerStart, nameStart, pos, name));
                    continue;
                }

                freeText = FreeTextOf(header, headerStart, nameStart);
                break;
            }

            // 键值参数：名称非法时与解析器一致，余下整体是自由文本。
            if (!IsValidName(name))
            {
                freeText = FreeTextOf(header, headerStart, nameStart);
                break;
            }

            pos++; // 跳过 '='
            var parameter = ReadValue(header, headerStart, nameStart, name, ref pos);
            parameters.Add(parameter);

            // 引号未闭合：余下全是那个没闭合的值，与解析器的"读到行尾"一致地就此收尾。
            if (parameter.IsUnterminated)
            {
                break;
            }
        }

        return new BlockHeaderSpan
        {
            HeaderStart = headerStart,
            HeaderText = header,
            Parameters = parameters,
            FreeText = freeText,
        };
    }

    /// <summary>裸标志（`toc`）：有名、无值。</summary>
    private static BlockHeaderParameter Flag(int headerStart, int nameStart, int pos, string name) => new()
    {
        Name = name,
        NameStart = headerStart + nameStart,
        ValueStart = headerStart + pos,
        ValueLength = 0,
        IsFlag = true,
    };

    /// <summary>
    /// 读一个键值参数的取值区间：双引号内（不含引号）或到下一个空白为止。
    /// <para>
    /// 引号未闭合时记 <see cref="BlockHeaderParameter.IsUnterminated"/>：参数确实在
    /// （解析器会把行尾当值），但位置**不猜**——读取侧据此给出可读原因。
    /// </para>
    /// </summary>
    private static BlockHeaderParameter ReadValue(
        string header,
        int headerStart,
        int nameStart,
        string name,
        ref int pos)
    {
        var namePosition = headerStart + nameStart;

        if (pos < header.Length && header[pos] == '"')
        {
            pos++;
            var quoted = pos;
            while (pos < header.Length && header[pos] != '"')
            {
                pos++;
            }

            if (pos >= header.Length)
            {
                return new BlockHeaderParameter
                {
                    Name = name,
                    NameStart = namePosition,
                    ValueStart = headerStart + quoted,
                    Quoted = true,
                    IsUnterminated = true,
                };
            }

            var length = pos - quoted;
            pos++; // 跳过结尾引号
            return new BlockHeaderParameter
            {
                Name = name,
                NameStart = namePosition,
                ValueStart = headerStart + quoted,
                ValueLength = length,
                Quoted = true,
            };
        }

        var bare = pos;
        while (pos < header.Length && !char.IsWhiteSpace(header[pos]))
        {
            pos++;
        }

        return new BlockHeaderParameter
        {
            Name = name,
            NameStart = namePosition,
            ValueStart = headerStart + bare,
            ValueLength = pos - bare,
        };
    }

    /// <summary>自由文本项：从非法名处一直到头部末尾（头部两端空白已去掉，故即解析器的自由文本）。</summary>
    private static BlockHeaderParameter FreeTextOf(string header, int headerStart, int nameStart) => new()
    {
        NameStart = headerStart + nameStart,
        ValueStart = headerStart + nameStart,
        ValueLength = header.Length - nameStart,
        IsFreeText = true,
    };

    private static int IndexOfWhitespace(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>头部解析结果：键值参数、标志参数与剩余自由文本。</summary>
    public sealed class HeaderParts
    {
        public Dictionary<string, string> Parameters { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Flags { get; } = new();

        public string FreeText { get; set; } = string.Empty;
    }

    /// <summary>
    /// 解析围栏头部：前导的 `名称=值` 视为参数（值为裸文本或双引号字符串），
    /// 单独出现的 `名称` 视为标志参数（等价于 `名称=true`），其余保留为自由文本。
    /// </summary>
    public static HeaderParts ParseHeader(string header)
    {
        var result = new HeaderParts();
        var pos = 0;
        var length = header.Length;

        while (pos < length)
        {
            while (pos < length && char.IsWhiteSpace(header[pos]))
            {
                pos++;
            }
            if (pos >= length)
            {
                break;
            }

            var nameStart = pos;
            while (pos < length && IsNameChar(header[pos]))
            {
                pos++;
            }
            var name = header[nameStart..pos];

            // 标志参数：其后不是 `=`，且名称合法。
            if (pos >= length || header[pos] != '=')
            {
                if (name.Length > 0 && IsValidName(name))
                {
                    result.Flags.Add(name);
                    continue;
                }
                // 非法名称：整体作为自由文本。
                result.FreeText = header[nameStart..].Trim();
                return result;
            }

            // 键值参数。
            if (!IsValidName(name))
            {
                result.FreeText = header[nameStart..].Trim();
                return result;
            }

            pos++; // 跳过 '='
            string value;
            if (pos < length && header[pos] == '"')
            {
                pos++;
                var sb = new StringBuilder();
                while (pos < length && header[pos] != '"')
                {
                    sb.Append(header[pos]);
                    pos++;
                }
                if (pos < length)
                {
                    pos++; // 跳过结尾引号
                }
                value = sb.ToString();
            }
            else
            {
                var valueStart = pos;
                while (pos < length && !char.IsWhiteSpace(header[pos]))
                {
                    pos++;
                }
                value = header[valueStart..pos];
            }

            result.Parameters[name] = value;
        }

        return result;
    }

    /// <summary>构成一个名称（参数名 / 标志名 / 块类型名）的字符集。</summary>
    /// <remarks>internal：块头改写器（<c>BlockHeaderWriter</c>）必须与解析器用**同一套**判定，
    /// 否则「改写后能被解析成什么」会出现两套答案。</remarks>
    internal static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';

    /// <summary>合法参数名：全小写字母、数字、下划线、连字符。</summary>
    internal static bool IsValidName(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }
        foreach (var c in name)
        {
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c == '_' || c == '-'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>解析命名色（标准 12.1）。</summary>
    public static bool TryParseNamedColor(string? text, out NamedColor color)
    {
        color = NamedColor.Black;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        switch (text.Trim().ToLowerInvariant())
        {
            case "black": color = NamedColor.Black; return true;
            case "white": color = NamedColor.White; return true;
            case "gray": case "grey": color = NamedColor.Gray; return true;
            case "navy": color = NamedColor.Navy; return true;
            case "red": color = NamedColor.Red; return true;
            case "orange": color = NamedColor.Orange; return true;
            case "yellow": color = NamedColor.Yellow; return true;
            case "green": color = NamedColor.Green; return true;
            case "teal": color = NamedColor.Teal; return true;
            case "blue": color = NamedColor.Blue; return true;
            case "purple": color = NamedColor.Purple; return true;
            case "cyan": color = NamedColor.Cyan; return true;
            case "magenta": color = NamedColor.Magenta; return true;
            case "brown": color = NamedColor.Brown; return true;
            case "olive": color = NamedColor.Olive; return true;
            case "maroon": color = NamedColor.Maroon; return true;
            case "danger": color = NamedColor.Danger; return true;
            case "warning": color = NamedColor.Warning; return true;
            case "info": color = NamedColor.Info; return true;
            case "success": color = NamedColor.Success; return true;
            default: return false;
        }
    }

    /// <summary>解析对齐取值（标准 12.1）。</summary>
    public static bool TryParseAlignment(string? text, out TextAlignment alignment)
    {
        alignment = TextAlignment.Left;
        switch (text?.Trim().ToLowerInvariant())
        {
            case "left": alignment = TextAlignment.Left; return true;
            case "center": alignment = TextAlignment.Center; return true;
            case "right": alignment = TextAlignment.Right; return true;
            case "justify": alignment = TextAlignment.Justify; return true;
            default: return false;
        }
    }

    /// <summary>解析字号档位（标准 12.1）。</summary>
    public static bool TryParseFontSize(string? text, out FontSizeScale size)
    {
        size = FontSizeScale.Normal;
        switch (text?.Trim().ToLowerInvariant())
        {
            case "small": size = FontSizeScale.Small; return true;
            case "normal": size = FontSizeScale.Normal; return true;
            case "large": size = FontSizeScale.Large; return true;
            case "xlarge": size = FontSizeScale.XLarge; return true;
            default: return false;
        }
    }

    /// <summary>解析章节编号样式（标准 9.2）。</summary>
}
