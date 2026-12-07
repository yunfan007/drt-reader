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
    private PrtBlock ParseFenceBlockByType(
        string typeName,
        ParsingHelpers.HeaderParts parts,
        ParsingHelpers.FenceLine fence,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        var container = TryParseContainerFence(typeName, parts, openerIndex, line, column, depth);
        if (container is not null)
        {
            return container;
        }

        switch (typeName)
        {
            case "meta":
                return ParseMetaBlock(openerIndex, line, column);

            case "refs":
                return ParseRefsBlock(openerIndex, line, column);

            case "theme":
                return ParseThemeBlock(parts, openerIndex, line, column);

            case "section":
                return ParseSectionBlock(parts, openerIndex, line, column, depth);

            case "columns":
                return ParseColumnsBlock(parts, openerIndex, line, column, depth);

            case "tabs":
                return ParseTabsBlock(parts, openerIndex, line, column, depth);

            case "text":
                return ParseTextStyleBlock(parts, openerIndex, line, column, depth);

            case "style":
                return ParseDocumentStyleBlock(openerIndex, line, column);

            case "align":
                return ParseAlignBlock(parts, openerIndex, line, column, depth);

            case "table":
                return ParseTableBlock(parts, openerIndex, line, column);

            case "figure":
                return ParseFigureBlock(parts, openerIndex, line, column, depth);

            case "equation":
                return ParseEquationBlock(parts, openerIndex, line, column);

            case "chart":
                return ParseChartBlock(parts, openerIndex, line, column);

            case "code":
            {
                var (body, _) = CaptureStructuredBody(openerIndex, "code", ignoreBareEnd: false);
                return new CodeBlock
                {
                    Language = GetParam(parts, "lang") ?? GetParam(parts, "language"),
                    Code = body,
                    Line = line,
                    Column = column,
                };
            }

            // 计算块（COMP）与未知块：见 ParseComputationOrUnknown。
            case "func":
            case "set":
            case "if":
            case "loop":
            case "run":
                return ParseComputationFence(typeName, fence, openerIndex, line, column);

            // 自定义类（15.13.3）：识别围栏与两字符方法围栏，类体按源码降级展示（11 章）。
            case "class":
                return ParseClassFence(openerIndex, line, column);

            default:
                return ParseUnknownFence(typeName, openerIndex, line, column);
        }
    }

    /// <summary>
    /// 计算块：合法构造只有 `run` 与 `func`（12.1）；`set` / `if` / `loop` 不是本标准定义的计算区
    /// （12 章首「唯一计算原则」），遇到要明确报错，而不是静默降级成一段没人执行的文本。
    /// 块体只捕获源码——执行由 PRTA 引擎在计算阶段做（12.1 阻塞式执行）。
    /// </summary>
    private PrtBlock ParseComputationFence(
        string typeName,
        ParsingHelpers.FenceLine fence,
        int openerIndex,
        int line,
        int column)
    {
        var computationKind = typeName switch
        {
            "func" => ComputationKind.Func,
            "set" => ComputationKind.Set,
            "if" => ComputationKind.If,
            "loop" => ComputationKind.Loop,
            _ => ComputationKind.Run,
        };
        var (raw, closed) = CaptureComputationBlock(typeName, openerIndex);
        if (!closed)
        {
            Report(PrtDiagnosticCodes.UnclosedFence, $"未闭合的围栏：`::: {typeName}` 缺少对应的结束围栏", openerIndex);
        }

        if (computationKind is ComputationKind.Set or ComputationKind.If or ComputationKind.Loop)
        {
            Report(
                PrtDiagnosticCodes.ComputationSyntax,
                $"`::: {typeName}` 不是本标准定义的计算构造（12 章「唯一计算原则」）；计算应写成 `::: run` 块，用 `EMIT @端口` 写入，并在正文用 `[[output:端口]]` 显示",
                openerIndex);
        }

        return new ComputationBlock
        {
            Kind = computationKind,
            Header = fence.Header,
            Source = raw,
            Line = line,
            Column = column,
        };
    }

    /// <summary>未知块类型：标准 14.4——严格模式报错，宽松模式按纯文本降级。</summary>
    private PrtBlock ParseUnknownFence(string typeName, int openerIndex, int line, int column)
    {
        Report(PrtDiagnosticCodes.UnknownBlockType, $"未知块类型「{typeName}」，已按纯文本降级", openerIndex);
        var (raw, _) = CaptureComputationBlock(typeName, openerIndex);
        return new UnknownBlock
        {
            TypeName = typeName,
            Body = raw,
            Line = line,
            Column = column,
        };
    }

    /// <summary>
    /// 自定义类块（15.13.3）：`::: class 名称(字段: 类型 …)` … `::: end class`；方法写成两字符围栏
    /// `:: 方法名(形参 …)` … `:: end method`，两字符围栏只在类体内识别。
    /// <para>
    /// 围栏边界必须在这里切准（含类体内绝不被当成三字符围栏的 `::` 行），否则一份完全合法的文档
    /// 会被切错块。块体交给计算阶段的类声明解析（<c>Prt.Core.Computation</c>）——
    /// 类只含声明、不执行，因此这块在渲染上仍按源码呈现，但声明本身参与文档级校验。
    /// </para>
    /// </summary>
    private PrtBlock ParseClassFence(int openerIndex, int line, int column)
    {
        var (raw, closed) = CaptureComputationBlock("class", openerIndex);
        if (!closed)
        {
            Report(
                PrtDiagnosticCodes.UnclosedFence,
                "未闭合的围栏：`::: class` 缺少对应的 `::: end class`",
                openerIndex);
        }

        return new UnknownBlock
        {
            TypeName = "class",
            Body = raw,
            RawText = raw,
            Line = line,
            Column = column,
        };
    }

    private PrtBlock ParseSectionBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        ValidateParameters(parts, openerIndex, "section", "id", "title", "numeration", "toc");

        var block = new SectionBlock
        {
            Id = GetParam(parts, "id"),
            Title = GetParam(parts, "title") ?? (parts.FreeText.Length > 0 ? parts.FreeText : null),
            IncludeInToc = parts.Parameters.TryGetValue("toc", out var tocText)
                           && ParsingHelpers.TryParseBoolean(tocText, out var tocValue)
                ? tocValue
                : true,
            Line = line,
            Column = column,
        };

        if (parts.Parameters.TryGetValue("numeration", out var numerationText))
        {
            if (ParsingHelpers.TryParseNumberingStyle(numerationText, out var style))
            {
                block.Numeration = style;
            }
            else
            {
                Report(PrtDiagnosticCodes.InvalidEnumeration, $"非法编号样式「{numerationText}」", openerIndex);
            }
        }

        _index++;
        block.Children.AddRange(ParseBlocks("section", depth + 1, openerIndex));

        // 标题回退（标准 9.2）：省略 title= 且块内以标题行开头时，该标题行作为章节标题。
        if (block.Title is null && block.Children.Count > 0 && block.Children[0] is HeadingBlock firstHeading)
        {
            block.Title = firstHeading.PlainText;
            block.Children.RemoveAt(0);
        }

        return block;
    }

    private PrtBlock ParseColumnsBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        ValidateParameters(parts, openerIndex, "columns", "cols");
        var cols = 2;
        if (parts.Parameters.TryGetValue("cols", out var colsText) && int.TryParse(colsText, out var parsed) && parsed > 0)
        {
            cols = parsed;
        }

        _index++;
        var children = ParseBlocks("columns", depth + 1, openerIndex);

        var layout = new LayoutBlock
        {
            Kind = LayoutKind.Columns,
            Columns = cols,
            Line = line,
            Column = column,
        };

        // 未包裹在 `::: column` 中的内容归入一个隐式栏。
        ColumnBlock? implicitColumn = null;
        foreach (var child in children)
        {
            if (child is ColumnBlock explicitColumn)
            {
                layout.ColumnItems.Add(explicitColumn);
                implicitColumn = null;
                continue;
            }
            if (implicitColumn is null)
            {
                implicitColumn = new ColumnBlock { Line = line, Column = column };
                layout.ColumnItems.Add(implicitColumn);
            }
            implicitColumn.Children.Add(child);
        }

        return layout;
    }

    private PrtBlock ParseTabsBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        _index++;
        var children = ParseBlocks("tabs", depth + 1, openerIndex);

        var layout = new LayoutBlock
        {
            Kind = LayoutKind.Tabs,
            Line = line,
            Column = column,
        };

        TabBlock? implicitTab = null;
        var tabIndex = 0;
        foreach (var child in children)
        {
            if (child is TabBlock explicitTab)
            {
                layout.TabItems.Add(explicitTab);
                implicitTab = null;
                continue;
            }
            if (implicitTab is null)
            {
                tabIndex++;
                implicitTab = new TabBlock { Name = $"标签 {tabIndex}", Line = line, Column = column };
                layout.TabItems.Add(implicitTab);
            }
            implicitTab.Children.Add(child);
        }

        return layout;
    }

    private PrtBlock ParseTextStyleBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        ValidateParameters(parts, openerIndex, "text", "color", "bg", "size", "align", "bold", "italic", "strike");

        var block = new TextStyleBlock { Line = line, Column = column };

        if (parts.Parameters.TryGetValue("color", out var colorText))
        {
            if (ParsingHelpers.TryParseNamedColor(colorText, out var color))
            {
                block.Color = color;
            }
            else
            {
                Report(PrtDiagnosticCodes.InvalidColor, $"非法颜色「{colorText}」，仅接受命名色（标准 12.1）", openerIndex);
            }
        }

        if (parts.Parameters.TryGetValue("size", out var sizeText))
        {
            if (ParsingHelpers.TryParseFontSize(sizeText, out var size))
            {
                block.Size = size;
            }
        }

        if (parts.Parameters.TryGetValue("align", out var alignText))
        {
            if (ParsingHelpers.TryParseAlignment(alignText, out var align))
            {
                block.Align = align;
            }
        }

        block.Bold = parts.Flags.Contains("bold") || GetBoolParam(parts, "bold");
        block.Italic = parts.Flags.Contains("italic") || GetBoolParam(parts, "italic");
        block.Strike = parts.Flags.Contains("strike") || GetBoolParam(parts, "strike");

        _index++;
        block.Children.AddRange(ParseBlocks("text", depth + 1, openerIndex));
        return block;
    }

    private PrtBlock ParseAlignBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        var alignText = parts.FreeText.Length > 0
            ? parts.FreeText
            : (parts.Flags.Count > 0 ? parts.Flags[0] : string.Empty);

        var block = new AlignBlock { Line = line, Column = column };
        if (ParsingHelpers.TryParseAlignment(alignText, out var align))
        {
            block.Align = align;
        }
        else
        {
            Report(PrtDiagnosticCodes.InvalidAttribute, $"非法对齐取值「{alignText}」", openerIndex);
        }

        _index++;
        block.Children.AddRange(ParseBlocks("align", depth + 1, openerIndex));
        return block;
    }

    private PrtBlock ParseTableBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column)
    {
        ValidateParameters(parts, openerIndex, "table", "id", "caption", "align");

        var block = new TableBlock
        {
            Id = GetParam(parts, "id"),
            Caption = GetParam(parts, "caption"),
            Line = line,
            Column = column,
        };

        if (parts.Parameters.TryGetValue("align", out var alignText)
            && ParsingHelpers.TryParseAlignment(alignText, out var align))
        {
            block.TableAlign = align switch
            {
                TextAlignment.Center => TableAlignment.Center,
                TextAlignment.Right => TableAlignment.Right,
                _ => TableAlignment.Left,
            };
        }

        var rows = new List<(string Text, int Line)>();
        _index++;
        while (_index < LineCount)
        {
            var fence = ParsingHelpers.ParseFenceLine(_source.Lines[_index].Text);
            if (fence.IsFence && fence.IsEnd)
            {
                _index++;
                break;
            }
            var text = _source.Lines[_index].Text;
            if (text.Trim().Length > 0)
            {
                rows.Add((text, AbsLine(_index)));
            }
            _index++;
        }

        TableModel? model;
        if (DeclaredTableParser.LooksDeclared(rows))
        {
            model = DeclaredTableParser.Parse(rows, _options, _diagnostics);
        }
        else
        {
            // 兼容写法：围栏内直接写管道行（给管道表挂 id / caption 的过渡写法）。
            // 9.2.1 要求块体以列声明开头，这里**故意放行**——本阅读器的内置文档与旧稿大量使用它，
            // 按 E_TABLE 处理会让它们整体不渲染。偏差与理由记在《符合性声明》的「已知偏差」里；
            // 新写的表格与「转为完整表」一律产出声明式（9.3），不再生成这种写法。
            model = TableParser.Parse(rows, _options, _diagnostics);
        }

        if (model is not null)
        {
            block.Table = model;
        }
        return block;
    }

    private PrtBlock ParseFigureBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        var block = new FigureBlock
        {
            Id = GetParam(parts, "id"),
            Caption = GetParam(parts, "caption"),
            Line = line,
            Column = column,
        };

        _index++;
        block.Children.AddRange(ParseBlocks("figure", depth + 1, openerIndex));

        // 题注/替代文本：从块体内首个图片语法中提取（标准 9.4）。
        foreach (var child in block.Children)
        {
            var image = FindImage(child);
            if (image is not null)
            {
                block.Alt = image.Alt;
                block.Source = image.Url;
                break;
            }
        }

        return block;
    }

    private PrtBlock ParseEquationBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column)
    {
        var (body, _) = CaptureStructuredBody(openerIndex, "equation", ignoreBareEnd: false);
        return new EquationBlock
        {
            Id = GetParam(parts, "id"),
            Caption = GetParam(parts, "caption"),
            Source = body,
            Line = line,
            Column = column,
        };
    }

    private PrtBlock ParseChartBlock(
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column)
    {
        var (body, _) = CaptureStructuredBody(openerIndex, "chart", ignoreBareEnd: false);
        var type = (GetParam(parts, "type") ?? string.Empty).Trim().ToLowerInvariant();
        var block = new ChartBlock
        {
            Id = GetParam(parts, "id"),
            Caption = GetParam(parts, "caption"),
            ChartType = type,
            Line = line,
            Column = column,
        };

        if (type is not ("bar" or "line" or "pie"))
        {
            Report(PrtDiagnosticCodes.Lex, "`::: chart` 的 type 必须是 bar / line / pie", openerIndex, column);
        }

        var rows = body.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.None)
            .Select(row => row.Trim())
            .Where(row => row.Length > 0)
            .ToList();
        if (rows.Count < 2)
        {
            Report(PrtDiagnosticCodes.Lex, "`::: chart` 至少需要表头行与一条分类记录", openerIndex, column);
            return block;
        }

        var header = rows[0].Split(',').Select(cell => cell.Trim()).ToList();
        if (header.Count < 2)
        {
            Report(PrtDiagnosticCodes.Lex, "`::: chart` 表头行至少要有分类轴与一个系列", openerIndex, column);
            return block;
        }

        block.CategoryAxis = header[0].Length == 0 ? "类别" : header[0];
        for (var i = 1; i < header.Count; i++)
        {
            block.Series.Add(header[i].Length == 0 ? "系列" + i : header[i]);
        }

        for (var r = 1; r < rows.Count; r++)
        {
            var cells = rows[r].Split(',').Select(cell => cell.Trim()).ToList();
            if (cells.Count == 0 || cells[0].Length == 0)
            {
                Report(PrtDiagnosticCodes.Lex, "`::: chart` 的分类名不能为空", openerIndex + r, column);
                continue;
            }

            if (type == "pie" && cells.Count != 2)
            {
                Report(PrtDiagnosticCodes.Lex, "`::: chart` 的 pie 图每条记录必须恰为分类 + 单值两列", openerIndex + r, column);
            }

            var values = new double[block.Series.Count];
            for (var c = 0; c < block.Series.Count; c++)
            {
                if (c + 1 >= cells.Count || cells[c + 1].Length == 0)
                {
                    values[c] = 0;
                    continue;
                }

                if (!double.TryParse(cells[c + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out values[c]))
                {
                    Report(PrtDiagnosticCodes.Lex, $"`::: chart` 的数值「{cells[c + 1]}」不是十进制数", openerIndex + r, column);
                    values[c] = 0;
                }
            }

            block.Categories.Add(cells[0]);
            block.Values.Add(values);
        }

        return block;
    }

    private static LinkInline? FindImage(PrtBlock block)
    {
        switch (block)
        {
            case ParagraphBlock p:
                foreach (var inline in p.Inlines)
                {
                    if (inline is LinkInline { IsImage: true } img)
                    {
                        return img;
                    }
                }
                break;
            case QuoteBlock q:
                foreach (var child in q.Children)
                {
                    var found = FindImage(child);
                    if (found is not null)
                    {
                        return found;
                    }
                }
                break;
        }
        return null;
    }

    // ─────────────────────────── 结构块：meta / refs / theme ───────────────────────────

}
