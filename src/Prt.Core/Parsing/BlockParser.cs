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
}
