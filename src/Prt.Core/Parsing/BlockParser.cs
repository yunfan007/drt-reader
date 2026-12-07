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
internal sealed class BlockParser
{
    private readonly SourceText _source;
    private readonly PrtOptions _options;
    private readonly DiagnosticBag _diagnostics;
    private readonly int _lineOffset;
    private readonly int _columnOffset;

    /// <summary>逐行容器前缀表（映射层 P0.2）：由最外层解析器持有，子解析器共用同一份。</summary>
    private readonly LinePrefixTable _prefixes;

    /// <summary>标签分隔符（提成字段：每次解析都新建数组会被 CA1861 记为热路径分配）。</summary>
    private static readonly char[] TagSeparators = { ',', '，', ';', '；' };

    /// <summary>glossary 条目分隔符（同上）。</summary>
    private static readonly char[] GlossarySeparators = { ';', '；' };

    private int _index;

    /// <summary>已出现过 `::: style`（标准 8.5：至多一个）。</summary>
    private bool _documentStyleSeen;

    /// <summary>已出现过正文内容块（标准 8.5：`::: style` 应出现在正文之前）。</summary>
    private bool _bodyContentSeen;

    public BlockParser(
        SourceText source,
        PrtOptions options,
        DiagnosticBag diagnostics,
        int lineOffset = 0,
        int columnOffset = 0,
        LinePrefixTable? prefixes = null)
    {
        _source = source;
        _options = options;
        _diagnostics = diagnostics;
        _lineOffset = lineOffset;
        _columnOffset = columnOffset;
        _prefixes = prefixes ?? new LinePrefixTable();
    }

    /// <summary>逐行容器前缀表（P0.2）：解析完成后由 <c>PrtParser</c> 交给 <c>PrtDocument</c>。</summary>
    public LinePrefixTable Prefixes => _prefixes;

    private int LineCount => _source.LineCount;

    private int AbsLine(int localIndex) => localIndex + 1 + _lineOffset;

    private int AbsColumn(int localColumn) => localColumn + _columnOffset;

    private void Report(string code, string message, int localLineIndex, int column = 1)
        => ParsingHelpers.Report(_diagnostics, _options.Strict, code, message, AbsLine(localLineIndex), AbsColumn(column));

    /// <summary>规范文档声明（DRT 标准 5.2）。</summary>
    private const string DocumentTypeDeclaration = "<DocType=DRT>";

    /// <summary>上一代声明（PRT 4.x）：只作兼容接受，规范值见 <see cref="DocumentTypeDeclaration"/>。</summary>
    private const string LegacyDocumentTypeDeclaration = "<DocType=PRT>";

    /// <summary>
    /// 文档声明是否逐字节合法（DRT 标准 5.2：半角、区分大小写、独占一行，只允许行首 BOM）。
    /// <para>
    /// 严格一字不差：`<DocType=drt>`、`<DocType = DRT>`、` <DocType=DRT>` 都不是声明，而是
    /// 标准 5.2 表格里明确列举的 <c>E_DOCHEAD</c> 情形——"差不多"在这里等于把
    /// 一条致命错误降格成一行正文。
    /// </para>
    /// </summary>
    private static bool IsDocumentHeader(string line)
    {
        var text = line.TrimStart('\uFEFF');
        return string.Equals(text.TrimEnd('\r'), DocumentTypeDeclaration, StringComparison.Ordinal);
    }

    /// <summary>首行是否为上一代声明 `<DocType=PRT>`（兼容接受，但按旧版声明提示）。</summary>
    private static bool IsLegacyDocumentHeader(string line)
    {
        var text = line.TrimStart('\uFEFF');
        return string.Equals(text.TrimEnd('\r'), LegacyDocumentTypeDeclaration, StringComparison.Ordinal);
    }

    /// <summary>本行是否**试图**写声明但写错了（用于报 <c>E_DOCHEAD</c> 而不是当正文渲染）。</summary>
    private static bool LooksLikeDocumentHeader(string line)
    {
        var text = line.TrimStart('\uFEFF').TrimStart();
        return text.StartsWith("<DocType", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>解析整篇文档。</summary>
    public DocumentBlock ParseDocument()
    {
        var document = new DocumentBlock { Line = 1, Column = 1 };

        // 标准 5.2：首行 `<DocType=DRT>` 是文档声明，只用于识别文件，不产生内容块。
        // 跳过它有两层必要：① 否则它会作为普通段落渲染出来（读者看到一行字面声明）；
        // ② 段落算「正文已开始」，会让紧随其后的 `::: style` 被误判为「出现在正文之后」。
        if (LineCount > 0 && IsDocumentHeader(_source.Lines[0].Text))
        {
            _index = 1;
        }
        else if (LineCount > 0 && IsLegacyDocumentHeader(_source.Lines[0].Text))
        {
            // 上一代声明：接受为等价声明（旧文档不至于因为改版就打不开），
            // 但按提示级诊断指明规范写法，方便作者逐份升级。
            _diagnostics.Info(
                PrtDiagnosticCodes.LegacyDocumentHeader,
                "文档类型声明为上一代写法 <DocType=PRT>，当前标准写作 <DocType=DRT>",
                1,
                1);
            _index = 1;
        }
        else if (LineCount > 0 && LooksLikeDocumentHeader(_source.Lines[0].Text))
        {
            // 写了但写错（大小写不符、等号两侧带空格、多余字符）：5.2 明列为 E_DOCHEAD。
            // 该行仍要跳过后面的解析——它是声明，不是正文，渲染出来只会让人多看一行乱码。
            ParsingHelpers.Report(
                _diagnostics,
                _options.Strict,
                PrtDiagnosticCodes.DocumentHeader,
                $"文档类型声明拼写不符：首行应逐字节写作 {DocumentTypeDeclaration}",
                1,
                1);
            _index = 1;
        }
        else if (_options.RequireDocumentHeader)
        {
            ParsingHelpers.Report(
                _diagnostics,
                _options.Strict,
                PrtDiagnosticCodes.DocumentHeader,
                $"首行缺少文档类型声明 {DocumentTypeDeclaration}",
                1,
                1);
        }

        document.Children.AddRange(ParseBlocks(null, 0, -1));

        // 中文文本格式检查（标准中文本格式规范：中英文间空格、中英文标点混用等）。
        // 严格模式下已有致命错误时不再追加这类"顺带检查"：21.4.2 要求单次最多一处致命错误，
        // 继续扫描只会在错误行之后堆出一串与主因无关的提示。
        if (_options.EnableChineseFormatCheck && !(_options.Strict && _diagnostics.ErrorCount > 0))
        {
            var fullText = _source.Text;
            var issues = ChineseTextFormatChecker.Check(fullText);
            foreach (var issue in issues)
            {
                var (line, column) = _source.GetLineColumn(issue.Offset);
                _diagnostics.Warn(
                    PrtDiagnosticCodes.ChineseFormatError,
                    issue.Description,
                    line,
                    column);
            }
        }

        return document;
    }

    /// <summary>
    /// 解析一个块序列。<paramref name="endType"/> 为 null 表示顶层；
    /// 非 null 时遇到匹配的结束围栏返回。围栏按 LIFO 闭合最近者（标准 8.7）。
    /// </summary>
    private List<PrtBlock> ParseBlocks(string? endType, int depth, int openerLocalIndex)
    {
        var blocks = new List<PrtBlock>();
        var closed = false;

        if (depth > _options.MaxFenceDepth)
        {
            Report(PrtDiagnosticCodes.NestingViolation, "围栏嵌套深度超出上限，已停止解析该层级", openerLocalIndex < 0 ? _index : openerLocalIndex);
            return blocks;
        }

        while (_index < LineCount)
        {
            var line = _source.Lines[_index];
            var fence = ParsingHelpers.ParseFenceLine(line.Text);

            if (fence.IsFence && fence.IsEnd)
            {
                if (endType is null)
                {
                    Report(PrtDiagnosticCodes.UnclosedFence, "多余的结束围栏：未找到与之匹配的起始围栏", _index);
                    _index++;
                    continue;
                }
                if (fence.TypeName is not null
                    && !string.Equals(fence.TypeName, endType, StringComparison.OrdinalIgnoreCase))
                {
                    Report(
                        PrtDiagnosticCodes.FenceTypeMismatch,
                        $"结束围栏类型「{fence.TypeName}」与当前未闭合的围栏类型「{endType}」不一致",
                        _index);
                }
                _index++;
                closed = true;
                break;
            }

            var beforeCount = blocks.Count;
            ParseOneBlock(blocks, depth);

            // 21.4.2：错误一旦发生即终止所在阶段，且单次处理最多报告一处致命错误。
            // 解析阶段对应「阶段①②」，因此严格模式下遇到首个错误就停止继续产出块，
            // 避免在错误行之后继续解析、给读者一串由同一处错误派生的连带诊断。
            if (_options.Strict && _diagnostics.ErrorCount > 0)
            {
                _index = LineCount;
                break;
            }

            // 标准 8.5：`::: style` 必须出现在正文之前——顶层首个非「前导块」出现后即视为正文已开始。
            if (depth == 0 && blocks.Count > beforeCount && !IsLeadingBlock(blocks[^1]))
            {
                _bodyContentSeen = true;
            }

            // 统一回填块级边界：块解析完成时 _index 已指向下一个未消费的行，
            // 故本块的最后一行是 _index-1。集中在这里回填的理由——
            // 若在各 Parse* 方法里逐个填写，十几种块类型迟早会有遗漏。
            // 从末尾往回填、遇到已填的就停：一次 ParseOneBlock 至多新增一个块。
            for (var i = blocks.Count - 1; i >= 0 && blocks[i].EndLine == 0; i--)
            {
                blocks[i].EndLine = Math.Max(blocks[i].Line, AbsLine(Math.Max(0, _index - 1)));
            }
        }

        if (endType is not null && !closed && !(_options.Strict && _diagnostics.ErrorCount > 0))
        {
            Report(
                PrtDiagnosticCodes.UnclosedFence,
                $"未闭合的围栏：`::: {endType}` 缺少对应的结束围栏",
                openerLocalIndex < 0 ? 0 : openerLocalIndex);
        }

        return blocks;
    }

    private void ParseOneBlock(List<PrtBlock> blocks, int depth)
    {
        var line = _source.Lines[_index];
        var text = line.Text;

        if (line.IsBlank)
        {
            _index++;
            return;
        }

        var trimStart = text.TrimStart();

        // 行注释（标准 6.5）：行首（忽略前导空白）以 `//` 开头，整行不进入渲染。
        if (trimStart.StartsWith("//", StringComparison.Ordinal))
        {
            _index++;
            return;
        }

        // 代码围栏（标准 8.2）：三个反引号或三个波浪。
        if (IsCodeFence(text))
        {
            blocks.Add(ParseCodeFence());
            return;
        }

        // 围栏块（标准 8.1）。
        var fence = ParsingHelpers.ParseFenceLine(text);
        if (fence.IsFence && !fence.IsEnd)
        {
            var block = ParseFenceBlock(fence, depth);

            // 块头区间元数据在这里**一次**挂上：围栏块只有 ParseFenceBlock 这一个入口，
            // 所以不存在"某个块类型漏挂、静默走回退"的可能（行号在此回填）。
            // 只记录区间，不动解析语义——块的字段仍由各 Parse* 方法照旧填。
            block.BlockHeader = ParsingHelpers.WithHeaderLine(fence.HeaderSpan, block.Line);
            blocks.Add(block);
            return;
        }

        // 基础块：标题。
        if (TryParseHeading(text, out var level, out var headingContent))
        {
            var heading = new HeadingBlock
            {
                Level = level,
                Line = AbsLine(_index),
                Column = AbsColumn(1),
                PlainText = InlineParser.ToPlainText(
                    InlineParser.Parse(headingContent, AbsLine(_index), AbsColumn(1), _options, _diagnostics)),
            };
            heading.Inlines.AddRange(
                InlineParser.Parse(headingContent, AbsLine(_index), AbsColumn(1), _options, _diagnostics));
            blocks.Add(heading);
            _index++;
            return;
        }

        // 基础块：分隔线。
        if (IsThematicBreak(text))
        {
            blocks.Add(new ThematicBreakBlock { Line = AbsLine(_index), Column = AbsColumn(1) });
            _index++;
            return;
        }

        // 基础块：引用。
        if (IsQuoteLine(text))
        {
            blocks.Add(ParseQuote(depth));
            return;
        }

        // 基础块：列表（含任务清单）。
        if (TryGetListInfo(text, out _, out _, out _, out _))
        {
            blocks.Add(ParseList(depth));
            return;
        }

        // 基础块：管道表（当前行含竖线，且下一行为分隔行）。
        if (TableParser.LooksLikeTableRow(text)
            && _index + 1 < LineCount
            && ParsingHelpers.IsTableSeparatorRow(_source.Lines[_index + 1].Text))
        {
            blocks.Add(ParsePipeTable());
            return;
        }

        // 其余：段落。
        blocks.Add(ParseParagraph());
    }

    // ────────────────────────────── 围栏块分发 ──────────────────────────────

    private PrtBlock ParseFenceBlock(ParsingHelpers.FenceLine fence, int depth)
    {
        var typeName = fence.TypeName ?? string.Empty;
        var openerIndex = _index;
        var line = AbsLine(openerIndex);
        var column = AbsColumn(1);
        var parts = ParsingHelpers.ParseHeader(fence.Header);

        if (TryParseSetFence(fence, typeName, openerIndex, line, column, out var setBlock))
        {
            return setBlock;
        }

        if (TryParseSemanticFence(typeName, parts, depth, openerIndex, line, column, out var semanticBlock))
        {
            return semanticBlock;
        }

        return ParseFenceBlockByType(typeName, parts, fence, openerIndex, line, column, depth);
    }

    /// <summary>
    /// `::: set 名称 = 表达式`：同一物理行写完时行尾自动闭合、单行自终止（标准 11.1）。
    /// <para>
    /// 但 `::: set` 不是本标准定义的计算构造（12 章「唯一计算原则」），因此**报 PRT0021**，
    /// 只把那段源码原样留下，免得正文里悄悄少一段文字。计算应改写为 `::: run` + `EMIT`。
    /// </para>
    /// </summary>
    private bool TryParseSetFence(
        ParsingHelpers.FenceLine fence,
        string typeName,
        int openerIndex,
        int line,
        int column,
        out PrtBlock block)
    {
        block = null!;
        if (typeName != "set" || fence.Header.Length == 0)
        {
            return false;
        }

        Report(
            PrtDiagnosticCodes.ComputationSyntax,
            "`::: set` 不是本标准定义的计算构造（12 章「唯一计算原则」）；请改用 `::: run` 块，用 `EMIT @端口` 写入，并在正文用 `[[output:端口]]` 显示",
            openerIndex);

        _index++;
        block = new ComputationBlock
        {
            Kind = ComputationKind.Set,
            Header = fence.Header,
            Source = _source.Lines[openerIndex].Text,
            Line = line,
            Column = column,
        };
        return true;
    }

    /// <summary>语义块（提示框 / 告示框等，标准 8.3）：标题可取自由文本或 `title=`。</summary>
    private bool TryParseSemanticFence(
        string typeName,
        ParsingHelpers.HeaderParts parts,
        int depth,
        int openerIndex,
        int line,
        int column,
        out PrtBlock block)
    {
        block = null!;
        if (!ParsingHelpers.TryParseSemanticKind(typeName, out var kind))
        {
            return false;
        }

        var semantic = new SemanticBlock
        {
            Kind = kind,
            Title = parts.FreeText.Length > 0 ? parts.FreeText : GetParam(parts, "title"),
            Line = line,
            Column = column,
        };
        _index++;
        semantic.Children.AddRange(ParseBlocks(typeName, depth + 1, openerIndex));
        block = semantic;
        return true;
    }

    /// <summary>
    /// 容器类围栏（摘要 / 分栏 / 栏 / 标签页 / 折叠）：统一"记下行列 → 递归解析子块 → 返回"。
    /// 不是容器时返回 <c>null</c>，由调用方继续按类型分派。
    /// </summary>
    private PrtBlock? TryParseContainerFence(
        string typeName,
        ParsingHelpers.HeaderParts parts,
        int openerIndex,
        int line,
        int column,
        int depth)
    {
        switch (typeName)
        {
            case "summary":
            {
                var block = new SummaryBlock { Line = line, Column = column };
                _index++;
                block.Children.AddRange(ParseBlocks(typeName, depth + 1, openerIndex));
                return block;
            }

            case "column":
            {
                var block = new ColumnBlock { Line = line, Column = column };
                _index++;
                block.Children.AddRange(ParseBlocks(typeName, depth + 1, openerIndex));
                return block;
            }

            case "tab":
            {
                var block = new TabBlock
                {
                    Name = GetParam(parts, "name"),
                    Line = line,
                    Column = column,
                };
                _index++;
                block.Children.AddRange(ParseBlocks(typeName, depth + 1, openerIndex));
                return block;
            }

            case "collapse":
            {
                var block = new LayoutBlock
                {
                    Kind = LayoutKind.Collapse,
                    Title = GetParam(parts, "title"),
                    DefaultOpen = GetBoolParam(parts, "default-open"),
                    Line = line,
                    Column = column,
                };
                _index++;
                block.Children.AddRange(ParseBlocks(typeName, depth + 1, openerIndex));
                return block;
            }

            default:
                return null;
        }
    }

    /// <summary>按类型名分派围栏块（元信息 / 结构 / 布局 / 表格 / 媒体 / 计算 / 未知）。</summary>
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
                case "date": metadata.Date = value; break;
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


