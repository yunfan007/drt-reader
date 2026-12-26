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
    /// <summary>前导块：不算「正文内容」（标准 8.5 的 `::: style` 位置约束以正文内容块为界）。</summary>
    private static bool IsLeadingBlock(PrtBlock block)
        => block is MetaBlock or DocumentStyleBlock or ThemeBlock or RefsBlock;

    private PrtBlock ParseDocumentStyleBlock(int openerIndex, int line, int column)
    {
        var block = new DocumentStyleBlock { Line = line, Column = column };
        var (body, _) = CaptureStructuredBody(openerIndex, "style", ignoreBareEnd: true);
        block.RawBody = body;
        ReportStylePosition(openerIndex);
        foreach (var entry in EnumerateStyleEntries(body, openerIndex))
        {
            ApplyStyleEntry(block, entry.Key, entry.Value, openerIndex);
        }

        return block;
    }

    /// <summary>标准 8.5：`::: style` 至多一个，且应出现在正文之前。</summary>
    private void ReportStylePosition(int openerIndex)
    {
        if (_documentStyleSeen)
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, "`::: style` 至多一个，重复出现（标准 8.5）", openerIndex);
        }
        else if (_bodyContentSeen)
        {
            Report(
                PrtDiagnosticCodes.InvalidAttribute,
                "`::: style` 应出现在正文之前（meta 之后、首个内容块之前，标准 8.5）",
                openerIndex);
        }

        _documentStyleSeen = true;
    }

    /// <summary>把块体按行拆成「键 / 值」，跳过空行与 `//` 行注释。</summary>
    private IEnumerable<KeyValuePair<string, string>> EnumerateStyleEntries(string body, int openerIndex)
    {
        foreach (var rawLine in body.Split('\n'))
        {
            var text = rawLine.Trim();
            if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                Report(
                    PrtDiagnosticCodes.InvalidAttribute,
                    $"样式行缺少「键: 值」形式：「{text}」（标准 8.5）",
                    openerIndex);
                continue;
            }

            yield return new KeyValuePair<string, string>(text[..colon].Trim(), text[(colon + 1)..].Trim());
        }
    }

    private void ApplyStyleEntry(DocumentStyleBlock block, string key, string value, int openerIndex)
    {
        switch (key.ToLowerInvariant())
        {
            case "align":
                ApplyStyleAlign(block, value, openerIndex);
                break;
            case "font":
                ApplyStyleFontChain(block, value, openerIndex);
                break;
            case "size":
                ApplyStyleSize(block, value, openerIndex);
                break;
            case "background":
                ApplyStyleBackground(block, value, openerIndex);
                break;
            case "watermark":
                block.Watermark = ParseWatermark(value, openerIndex);
                break;
            default:
                Report(PrtDiagnosticCodes.InvalidAttribute, $"未知样式键「{key}」（标准 8.5 取值封闭）", openerIndex);
                break;
        }
    }

    private void ApplyStyleAlign(DocumentStyleBlock block, string value, int openerIndex)
    {
        if (ParsingHelpers.TryParseAlignment(value, out var align))
        {
            block.Align = align;
            return;
        }

        Report(PrtDiagnosticCodes.InvalidAttribute, $"非法对齐取值「{value}」（标准 8.5）", openerIndex);
    }

    private void ApplyStyleBackground(DocumentStyleBlock block, string value, int openerIndex)
    {
        if (ParsingHelpers.TryParseNamedColor(value, out var background))
        {
            block.Background = background;
            return;
        }

        Report(PrtDiagnosticCodes.InvalidColor, $"非法底纹颜色「{value}」，仅接受命名色（标准 8.5）", openerIndex);
    }

    private void ApplyStyleSize(DocumentStyleBlock block, string value, int openerIndex)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) && size is >= 8 and <= 72)
        {
            block.FontSize = size;
            return;
        }

        Report(PrtDiagnosticCodes.InvalidAttribute, $"非法字号「{value}」（取 8–72 的整数，标准 8.5）", openerIndex);
    }

    /// <summary>字族回退链：逗号分隔，末项必须是通用族（sans / mono / serif），名字限定在白名单内。</summary>
    private void ApplyStyleFontChain(DocumentStyleBlock block, string value, int openerIndex)
    {
        var names = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (names.Length == 0)
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, "字体回退链为空（标准 8.5）", openerIndex);
            return;
        }

        var invalid = names.FirstOrDefault(name => !IsAllowedFontName(name));
        if (invalid is not null)
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, $"字体名「{invalid}」不在白名单内（标准 8.5）", openerIndex);
            return;
        }

        if (!IsGenericFamily(names[^1]))
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, "字体回退链的末项必须是通用族 sans / mono / serif（标准 8.5）", openerIndex);
            return;
        }

        block.FontChain = names;
    }

    private static bool IsGenericFamily(string name)
        => name is "sans" or "mono" or "serif";

    private static bool IsAllowedFontName(string name)
        => IsGenericFamily(name) || name is "思源黑体" or "思源宋体" or "微软雅黑" or "宋体" or "黑体" or "Consolas";

    /// <summary>水印：`文字 [| key=value …]`，字段 angle / opacity / color / size（标准 8.5）。</summary>
    private WatermarkStyle? ParseWatermark(string value, int openerIndex)
    {
        const string escapedPipe = "\u0001";
        var segments = value.Replace("\\|", escapedPipe, StringComparison.Ordinal)
            .Split('|', StringSplitOptions.TrimEntries);
        var text = segments[0].Replace(escapedPipe, "|", StringComparison.Ordinal);
        if (text.Length == 0)
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, "水印缺少文字（标准 8.5）", openerIndex);
            return null;
        }

        var watermark = new WatermarkStyle { Text = text };
        foreach (var segment in segments.Skip(1))
        {
            var eq = segment.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                Report(PrtDiagnosticCodes.InvalidAttribute, $"水印字段缺少「键=值」形式：「{segment}」（标准 8.5）", openerIndex);
                return null;
            }

            if (!ApplyWatermarkField(watermark, segment[..eq].Trim(), segment[(eq + 1)..].Trim(), openerIndex))
            {
                return null;
            }
        }

        return watermark;
    }

    private bool ApplyWatermarkField(WatermarkStyle watermark, string key, string value, int openerIndex)
    {
        switch (key.ToLowerInvariant())
        {
            case "angle":
                return TryAssignWatermarkNumber(value, -90, 90, v => watermark.Angle = (int)v, openerIndex, "angle");
            case "opacity":
                return TryAssignWatermarkNumber(value, 0, 1, v => watermark.Opacity = v, openerIndex, "opacity");
            case "size":
                return TryAssignWatermarkNumber(value, 8, 200, v => watermark.Size = (int)v, openerIndex, "size");
            case "color":
                if (ParsingHelpers.TryParseNamedColor(value, out var color))
                {
                    watermark.Color = color;
                    return true;
                }

                Report(PrtDiagnosticCodes.InvalidColor, $"非法水印颜色「{value}」（标准 8.5）", openerIndex);
                return false;
            default:
                Report(PrtDiagnosticCodes.InvalidAttribute, $"未知水印字段「{key}」（标准 8.5）", openerIndex);
                return false;
        }
    }

    private bool TryAssignWatermarkNumber(
        string text,
        double min,
        double max,
        Action<double> assign,
        int openerIndex,
        string field)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && number >= min
            && number <= max)
        {
            assign(number);
            return true;
        }

        Report(PrtDiagnosticCodes.InvalidAttribute, $"水印字段「{field}」取值「{text}」超出 {min}–{max}（标准 8.5）", openerIndex);
        return false;
    }

    /// <summary>写入 meta.date 并按 8.1 校验形态：只接受 YYYY-MM-DD，严格报错、宽松记警告。</summary>
    private void AssignMetaDate(PrtMetadata metadata, string value, int line, int column)
    {
        metadata.Date = value;
        if (ParsingHelpers.TryParseMetaDate(value, out _))
        {
            return;
        }

        ParsingHelpers.Report(
            _diagnostics,
            _options.Strict,
            PrtDiagnosticCodes.InvalidMetaEntry,
            $"元数据 date 必须是合法日期（YYYY-MM-DD，固定位数）：「{value}」",
            line,
            column);
    }

    private PrtBlock ParseMetaBlock(int openerIndex, int line, int column)
    {
        var (body, _) = CaptureStructuredBody(openerIndex, "meta", ignoreBareEnd: true);
        var metadata = new PrtMetadata();
        var bodyLines = body.Split('\n');

        foreach (var rawLine in bodyLines)
        {
            var text = rawLine.Trim();
            if (text.Length == 0)
            {
                continue;
            }
            var colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.InvalidMetaEntry,
                    $"元数据行缺少「键: 值」形式：「{text}」",
                    line,
                    column);
                continue;
            }

            var key = text[..colon].Trim();
            var value = Unquote(text[(colon + 1)..].Trim());

            switch (key.ToLowerInvariant())
            {
                case "title": metadata.Title = value; break;
                case "subtitle": metadata.Subtitle = value; break;
                case "author": metadata.Authors.Add(value); break;
                case "version": metadata.Version = value; break;
                case "date": AssignMetaDate(metadata, value, line, column); break;
                case "timezone": metadata.Timezone = value; break;
                case "lang": metadata.Language = value; break;
                case "theme": metadata.Theme = value; break;
                case "tags":
                    foreach (var tag in value.Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries))
                    {
                        metadata.Tags.Add(tag.Trim());
                    }
                    break;
                case "toc":
                    if (ParsingHelpers.TryParseBoolean(value, out var toc)) metadata.Toc = toc;
                    break;
                case "numeration":
                    if (ParsingHelpers.TryParseNumberingStyle(value, out var style)) metadata.Numeration = style;
                    break;
                case "page": metadata.Page = value; break;
                case "margin": metadata.Margin = value; break;
                case "strict":
                    if (ParsingHelpers.TryParseBoolean(value, out var strict)) metadata.Strict = strict;
                    break;
                case "glossary":
                    ParseGlossaryValue(value, metadata);
                    break;
                default:
                    if (key.StartsWith("custom.", StringComparison.OrdinalIgnoreCase))
                    {
                        metadata.Custom[key["custom.".Length..]] = value;
                    }
                    else
                    {
                        ParsingHelpers.Report(
                            _diagnostics,
                            _options.Strict,
                            PrtDiagnosticCodes.InvalidMetaEntry,
                            $"未知元数据键「{key}」，已忽略",
                            line,
                            column);
                    }
                    break;
            }
        }

        return new MetaBlock { Metadata = metadata, Line = line, Column = column };
    }

    /// <summary>
    /// 解析 glossary 值。已确认格式：`<术语>: <定义>`（或 `<术语>=<定义>`），
    /// 多条以 `;` / `；` / 换行分隔。
    /// </summary>
    private static void ParseGlossaryValue(string value, PrtMetadata metadata)
    {
        var segments = value.Split(GlossarySeparators, StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            var s = segment.Trim();
            if (s.Length == 0)
            {
                continue;
            }
            var separator = s.IndexOf('=', StringComparison.Ordinal);
            var colon = s.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0 && (separator < 0 || colon < separator))
            {
                separator = colon;
            }
            if (separator <= 0)
            {
                continue;
            }
            var term = s[..separator].Trim();
            var def = s[(separator + 1)..].Trim();
            if (term.Length > 0)
            {
                metadata.Glossary.Add(new GlossaryEntry(term, Unquote(def)));
            }
        }
    }

    private PrtBlock ParseRefsBlock(int openerIndex, int line, int column)
    {
        var (body, _) = CaptureStructuredBody(openerIndex, "refs", ignoreBareEnd: true);
        var block = new RefsBlock { Line = line, Column = column };
        var bodyLines = body.Split('\n');

        foreach (var rawLine in bodyLines)
        {
            var text = rawLine.Trim();
            if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var eq = text.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.InvalidMetaEntry,
                    $"refs 行缺少「别名 = 目标ID」形式：「{text}」",
                    line,
                    column);
                continue;
            }

            var alias = text[..eq].Trim();
            var rest = text[(eq + 1)..];

            // 目标 ID 中的字面 `|` 需写作 `\|`（标准 9.4）。
            string targetId;
            string? display = null;
            var barIndex = FindUnescapedBar(rest);
            if (barIndex >= 0)
            {
                targetId = ParsingHelpers.Unescape(rest[..barIndex].Trim());
                display = rest[(barIndex + 1)..].Trim();
                if (display.Length == 0)
                {
                    display = null;
                }
            }
            else
            {
                targetId = ParsingHelpers.Unescape(rest.Trim());
            }

            block.Entries.Add(new RefEntry
            {
                Alias = alias,
                TargetId = targetId,
                DefaultDisplay = display,
                Line = line,
                Column = column,
            });
        }

        return block;
    }

    private static int FindUnescapedBar(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }
            if (text[i] == '|')
            {
                return i;
            }
        }
        return -1;
    }

    private PrtBlock ParseThemeBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column)
    {
        var block = new ThemeBlock
        {
            Name = GetParam(parts, "name"),
            Base = GetParam(parts, "base"),
            Line = line,
            Column = column,
        };

        var (body, _) = CaptureStructuredBody(openerIndex, "theme", ignoreBareEnd: false);
        foreach (var rawLine in body.Split('\n'))
        {
            var text = rawLine.Trim();
            if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }
            var colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                ParsingHelpers.Report(
                    _diagnostics,
                    _options.Strict,
                    PrtDiagnosticCodes.InvalidAttribute,
                    $"主题变量缺少「名称: 值」形式：「{text}」",
                    line,
                    column);
                continue;
            }
            var name = text[..colon].Trim();
            var value = text[(colon + 1)..].Trim();
            block.Variables.Add(new KeyValuePair<string, string>(name, value));
        }

        return block;
    }

    // ────────────────────────────── 基础块 ──────────────────────────────

    private CodeBlock ParseCodeFence()
    {
        var firstText = _source.Lines[_index].Text;
        var trimmed = firstText.TrimStart();
        var marker = trimmed[0];

        // 起始围栏的长度：连续同种字符的个数（标准 8.2 要求至少 3）。
        var fenceLength = 0;
        while (fenceLength < trimmed.Length && trimmed[fenceLength] == marker)
        {
            fenceLength++;
        }

        var language = trimmed.TrimStart(marker).Trim();
        var startLine = AbsLine(_index);

        _index++;
        var sb = new StringBuilder();
        var closed = false;
        while (_index < LineCount)
        {
            var t = _source.Lines[_index].Text.TrimStart();
            if (t.Length >= 3 && t[0] == marker && t[1] == marker && t[2] == marker)
            {
                _index++;
                closed = true;
                break;
            }
            sb.Append(_source.Lines[_index].Text).Append('\n');
            _index++;
        }

        return new CodeBlock
        {
            Language = language.Length == 0 ? null : language,
            Code = sb.ToString().TrimEnd('\n'),
            FenceMarker = marker,
            FenceLength = Math.Max(3, fenceLength),
            FenceClosed = closed,
            Line = startLine,
            Column = AbsColumn(1),
        };
    }

}
