using System.Globalization;
using System.Text;
using Prt.Core.Diagnostics;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using Prt.Core.Text;

namespace Prt.Core.Parsing;

/// <summary>
/// 块级解析器，实现《PRT 标准》第 8 章的围栏语法（栈式 LIFO 嵌套）、
/// 基础块（标题/段落/列表/引用/代码/分隔线/管道表）、
/// 语义块（8.3）、布局块（8.4）、结构块（8.5 / 第 9–10 章）与计算块（8.6）的降级捕获。
/// </summary>
internal sealed partial class BlockParser
{
    private QuoteBlock ParseQuote(int depth)
    {
        var collected = new List<(string Text, int AbsLine)>();
        var startLine = AbsLine(_index);

        while (_index < LineCount)
        {
            var text = _source.Lines[_index].Text;
            if (!IsQuoteLine(text))
            {
                break;
            }
            var trimmed = text.TrimStart();
            var content = trimmed[1..];
            if (content.StartsWith(' '))
            {
                content = content[1..];
            }
            collected.Add((content, AbsLine(_index)));

            // 映射层（P0.2）：记下这一行被剥掉的引用前缀（嵌套引用会累积成 `> > `）。
            // 写入侧据此把跨行内容逐行补回前缀，而不是拿块自身的列号反推。
            _prefixes.Append(AbsLine(_index), text[..(text.Length - content.Length)]);

            _index++;
        }

        var quote = new QuoteBlock { Line = startLine, Column = AbsColumn(1) };
        var sub = CreateSubParser(collected, 2);
        quote.Children.AddRange(sub.ParseBlocks(null, depth + 1, -1));
        return quote;
    }

    private PrtBlock ParsePipeTable()
    {
        var rows = new List<(string Text, int Line)>();
        var startLine = AbsLine(_index);
        while (_index < LineCount && TableParser.LooksLikeTableRow(_source.Lines[_index].Text))
        {
            rows.Add((_source.Lines[_index].Text, AbsLine(_index)));
            _index++;
        }

        var model = TableParser.Parse(rows, _options, _diagnostics) ?? new TableModel();
        return new PipeTableBlock { Table = model, Line = startLine, Column = AbsColumn(1) };
    }

    private ParagraphBlock ParseParagraph()
    {
        var startLine = AbsLine(_index);
        var inlines = new List<PrtInline>();
        var first = true;

        while (_index < LineCount)
        {
            var line = _source.Lines[_index];
            if (line.IsBlank || (!first && IsBlockStartInternal(_index)))
            {
                break;
            }
            if (!first)
            {
                inlines.Add(new LineBreakInline { Line = AbsLine(_index), Column = AbsColumn(1) });
            }
            inlines.AddRange(InlineParser.Parse(line.Text, AbsLine(_index), AbsColumn(1), _options, _diagnostics));
            first = false;
            _index++;
        }

        var paragraph = new ParagraphBlock { Line = startLine, Column = AbsColumn(1) };
        paragraph.Inlines.AddRange(inlines);
        return paragraph;
    }

    private PrtBlock ParseList(int depth)
    {
        var startLine = AbsLine(_index);
        var baseIndent = GetIndent(_source.Lines[_index].Text);
        TryGetListInfo(_source.Lines[_index].Text, out var ordered, out _, out _, out var startNumber);

        var list = new ListBlock
        {
            Ordered = ordered,
            StartNumber = startNumber,
            Line = startLine,
            Column = AbsColumn(baseIndent + 1),
        };

        while (_index < LineCount)
        {
            var text = _source.Lines[_index].Text;
            if (text.Trim().Length == 0)
            {
                break;
            }

            var indent = GetIndent(text);
            if (indent != baseIndent)
            {
                break;
            }

            if (!TryGetListInfo(text, out var itemOrdered, out var markerLength, out var isTask, out _)
                || itemOrdered != ordered)
            {
                break;
            }

            var itemLine = AbsLine(_index);
            var contentColumn = indent + markerLength + 1;
            var content = text[(indent + markerLength)..];
            if (content.StartsWith(' '))
            {
                content = content[1..];
            }

            var item = new ListItemBlock
            {
                IsTask = isTask,
                Line = itemLine,
                Column = AbsColumn(indent + 1),
            };

            if (isTask)
            {
                content = ParseTaskMarker(content, out var isChecked);
                item.IsChecked = isChecked;
            }

            item.Inlines.AddRange(InlineParser.Parse(content, itemLine, AbsColumn(contentColumn), _options, _diagnostics));

            // P3（列表一期）：把该行的**缩进**登记为逐行前缀。
            // 子块的写入侧（续行补缩进、条目内插入子块）要的就是这个值——
            // 条目正文的行内区间由解析器给，缩进则由这里给，写入侧不再拿"块列号"反推。
            _prefixes.Append(itemLine, new string(' ', indent));
            _index++;

            // 收集该项的续行（缩进更深者），作为子块解析。
            var continuation = new List<(string Text, int AbsLine)>();
            while (_index < LineCount)
            {
                var next = _source.Lines[_index].Text;
                if (next.Trim().Length == 0)
                {
                    break;
                }
                var nextIndent = GetIndent(next);
                if (nextIndent <= baseIndent)
                {
                    break;
                }
                _prefixes.Append(AbsLine(_index), new string(' ', nextIndent));
                continuation.Add((next, AbsLine(_index)));
                _index++;
            }

            if (continuation.Count > 0)
            {
                var sub = CreateSubParser(continuation, 0);
                item.Children.AddRange(sub.ParseBlocks(null, depth + 1, -1));
            }

            list.Items.Add(item);
        }

        return list;
    }

    private static string ParseTaskMarker(string content, out bool isChecked)
    {
        isChecked = false;
        if (content.Length >= 3 && content[0] == '[')
        {
            var marker = content[1];
            if ((marker == ' ' || marker is 'x' or 'X') && content[2] == ']')
            {
                isChecked = marker is 'x' or 'X';
                var rest = content[3..];
                return rest.StartsWith(' ') ? rest[1..] : rest;
            }
        }
        return content;
    }

    // ────────────────────────────── 通用工具 ──────────────────────────────

    private BlockParser CreateSubParser(List<(string Text, int AbsLine)> lines, int columnOffset)
    {
        var sb = new StringBuilder();
        foreach (var (text, _) in lines)
        {
            sb.Append(text).Append('\n');
        }
        var source = SourceText.From(sb.ToString());
        var lineOffset = lines.Count > 0 ? lines[0].AbsLine - 1 : 0;
        return new BlockParser(source, _options, _diagnostics, lineOffset, _columnOffset + columnOffset, _prefixes);
    }

    /// <summary>
    /// 捕获结构块（meta / refs / theme / equation / code）的块体文本。
    /// <paramref name="ignoreBareEnd"/> 为 true 时，裸 `:::` 行按可选分隔处理并忽略（标准 9.1）。
    /// </summary>
    private (string Body, bool Closed) CaptureStructuredBody(int openerIndex, string typeName, bool ignoreBareEnd)
    {
        var sb = new StringBuilder();
        _index = openerIndex + 1;
        var closed = false;

        while (_index < LineCount)
        {
            var text = _source.Lines[_index].Text;
            var fence = ParsingHelpers.ParseFenceLine(text);
            if (fence.IsFence && fence.IsEnd)
            {
                if (fence.IsBare && ignoreBareEnd)
                {
                    _index++;
                    continue;
                }
                _index++;
                closed = true;
                break;
            }
            sb.Append(text).Append('\n');
            _index++;
        }

        return (sb.ToString().TrimEnd('\n'), closed);
    }

    /// <summary>
    /// 捕获计算块 / 未知块的原始文本。`if` 的 `::: elif` / `::: else` 分支标记不增加嵌套层级。
    /// </summary>
    private (string Raw, bool Closed) CaptureComputationBlock(string rootType, int openerIndex)
    {
        var sb = new StringBuilder();
        sb.Append(_source.Lines[openerIndex].Text).Append('\n');
        _index = openerIndex + 1;
        var depth = 1;

        while (_index < LineCount)
        {
            var text = _source.Lines[_index].Text;
            var fence = ParsingHelpers.ParseFenceLine(text);
            if (fence.IsFence)
            {
                if (fence.IsEnd)
                {
                    depth--;
                    sb.Append(text).Append('\n');
                    _index++;
                    if (depth == 0)
                    {
                        return (sb.ToString().TrimEnd('\n'), true);
                    }
                    continue;
                }

                var isBranchMarker = string.Equals(rootType, "if", StringComparison.OrdinalIgnoreCase)
                    && (string.Equals(fence.TypeName, "elif", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(fence.TypeName, "else", StringComparison.OrdinalIgnoreCase));
                if (!isBranchMarker)
                {
                    depth++;
                }
                sb.Append(text).Append('\n');
                _index++;
                continue;
            }

            sb.Append(text).Append('\n');
            _index++;
        }

        return (sb.ToString().TrimEnd('\n'), false);
    }

    private void ValidateParameters(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        string blockName,
        params string[] allowed)
    {
        var set = new HashSet<string>(allowed, StringComparer.OrdinalIgnoreCase);
        foreach (var key in parts.Parameters.Keys)
        {
            if (!set.Contains(key))
            {
                Report(PrtDiagnosticCodes.UnknownParameter, $"块「{blockName}」的未知参数「{key}」，已忽略", openerIndex);
            }
        }
        foreach (var flag in parts.Flags)
        {
            if (!set.Contains(flag))
            {
                Report(PrtDiagnosticCodes.UnknownParameter, $"块「{blockName}」的未知标志「{flag}」，已忽略", openerIndex);
            }
        }
    }

    private static string? GetParam(ParsingHelpers.HeaderParts parts, string key)
        => parts.Parameters.TryGetValue(key, out var value) && value.Length > 0 ? value : null;

    private static bool GetBoolParam(ParsingHelpers.HeaderParts parts, string key)
        => parts.Parameters.TryGetValue(key, out var value)
           && ParsingHelpers.TryParseBoolean(value, out var result)
           && result;

    private static string Unquote(string text)
    {
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            return text[1..^1];
        }
        return text;
    }

    private static int GetIndent(string text)
    {
        var indent = 0;
        while (indent < text.Length && text[indent] == ' ')
        {
            indent++;
        }
        return indent;
    }

    private static bool IsCodeFence(string text)
    {
        var t = text.TrimStart();
        return t.StartsWith("```", StringComparison.Ordinal) || t.StartsWith("~~~", StringComparison.Ordinal);
    }

    private static bool IsQuoteLine(string text)
    {
        var t = text.TrimStart();
        return t.Length > 0 && t[0] == '>';
    }

    private static bool IsThematicBreak(string text)
    {
        var t = text.Trim();
        if (t.Length < 3)
        {
            return false;
        }
        var dashCount = 0;
        foreach (var c in t)
        {
            if (c == '-')
            {
                dashCount++;
            }
            else if (c != ' ')
            {
                return false;
            }
        }
        return dashCount >= 3;
    }

    private static bool TryParseHeading(string text, out int level, out string content)
    {
        level = 0;
        content = string.Empty;

        var t = text.TrimStart();
        var count = 0;
        while (count < t.Length && t[count] == '#')
        {
            count++;
        }
        if (count == 0 || count > 6)
        {
            return false;
        }
        if (count < t.Length && t[count] != ' ')
        {
            // `##标题` 缺空格：不构成标题（标准 8.2 / 6.4）。
            return false;
        }

        level = count;
        content = t[count..].Trim();
        return true;
    }

    /// <summary>识别列表项：无序（`-`/`*`/`+` + 空白）或有序（`数字.` + 空白）。</summary>
    private static bool TryGetListInfo(
        string text,
        out bool ordered,
        out int markerLength,
        out bool isTask,
        out int startNumber)
    {
        ordered = false;
        markerLength = 0;
        isTask = false;
        startNumber = 1;

        var indent = GetIndent(text);
        if (indent >= text.Length)
        {
            return false;
        }

        var rest = text[indent..];

        // 分隔线优先（`---` 是分隔线，不是列表）。
        if (IsThematicBreak(text))
        {
            return false;
        }

        if (rest[0] is '-' or '*' or '+')
        {
            if (rest.Length < 2 || rest[1] != ' ')
            {
                return false;
            }
            ordered = false;
            markerLength = 1;
            var content = rest.Length > 2 ? rest[2..] : string.Empty;
            isTask = content.Length >= 3 && content[0] == '[' && content[2] == ']'
                     && (content[1] == ' ' || content[1] is 'x' or 'X');
            return true;
        }

        var digits = 0;
        while (digits < rest.Length && char.IsDigit(rest[digits]))
        {
            digits++;
        }
        if (digits > 0 && digits + 1 <= rest.Length - 1 && rest[digits] == '.' && rest[digits + 1] == ' ')
        {
            ordered = true;
            markerLength = digits + 1;
            // 不检查 TryParse 的返回值也算正确：失败时 out 为 0，与显式写 0 / 负数同样按 1 处理（D-18：不抛异常）。
            if (!int.TryParse(rest[..digits], out startNumber) || startNumber <= 0)
            {
                startNumber = 1;
            }
            var content = rest[(digits + 2)..];
            isTask = content.Length >= 3 && content[0] == '[' && content[2] == ']'
                     && (content[1] == ' ' || content[1] is 'x' or 'X');
            return true;
        }

        return false;
    }

    private bool IsBlockStartInternal(int index)
    {
        var line = _source.Lines[index];
        if (line.IsBlank)
        {
            return true;
        }
        var text = line.Text;
        var trimStart = text.TrimStart();
        if (trimStart.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }
        if (IsCodeFence(text))
        {
            return true;
        }
        var fence = ParsingHelpers.ParseFenceLine(text);
        if (fence.IsFence)
        {
            return true;
        }
        if (TryParseHeading(text, out _, out _))
        {
            return true;
        }
        if (IsThematicBreak(text))
        {
            return true;
        }
        if (IsQuoteLine(text))
        {
            return true;
        }
        if (TryGetListInfo(text, out _, out _, out _, out _))
        {
            return true;
        }
        if (TableParser.LooksLikeTableRow(text)
            && index + 1 < LineCount
            && ParsingHelpers.IsTableSeparatorRow(_source.Lines[index + 1].Text))
        {
            return true;
        }
        return false;
    }
}
