using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Export;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组补充：**声明式表格与文档类型声明**（<see cref="SelfTest"/> 的 partial）。
/// <para>
/// 两条都是《PRT 标准》里"写了却没实现"的地方，用标准原文的示例当夹具：
/// 9.2 的声明式表格（列声明 / 表头分组 / 表体 / 表尾 / <c>^N</c> / <c>vM</c> / 单元格寻址）
/// 与 5.2 的 <c>E_DOCHEAD</c>。夹具直接抄标准，避免"按实现写测试"。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>9.2 的示例表（标准原文，含表头分组、表尾与 Decimal 列）。</summary>
    private const string DeclaredTableFixture =
        "::: table id=\"t-rev\" caption=\"季度收入汇总\" align=\"center\"\n"
        + "### 季度\n"
        + "### 收入 | type=Decimal | align=end | width=20%\n"
        + "### 毛利率 | type=Decimal | align=end | width=20%\n"
        + "::header\n"
        + "Line 1 :: 名称 ^2 :: 毛利率\n"
        + "::body\n"
        + "Line 1 :: Q1 :: 100 :: 25%\n"
        + "Line 2 :: Q2 :: 120 :: 26%\n"
        + "::footer\n"
        + "Line 1 :: 合计 :: 220 :: 25.5%\n"
        + "::: end table\n";

    /// <summary>9.2.5 的合并示例表（跨行 <c>v2</c>）。</summary>
    private const string DeclaredMergeFixture =
        "::: table id=\"t-mat\" caption=\"数据矩阵\"\n"
        + "### 时间\n"
        + "### 年份\n"
        + "### 季度 | align=center\n"
        + "::header\n"
        + "Line 1 :: 时间 ^2 :: 季度\n"
        + "::body\n"
        + "Line 1 :: 2025 :: Q1 :: 100\n"
        + "Line 2 :: 2025 :: Q2 :: 120\n"
        + "Line 3 :: 2025 v2 :: Q3 :: 90\n"
        + "Line 4 :: Q4 :: 80\n"
        + "::: end table\n";

    /// <summary>把声明式表格的用例挂进「表格与列表」组（由 <c>RunTableListCasesAsync</c> 调用）。</summary>
    private static void RunDeclaredTableCases(CaseRunner runner)
    {
        runner.Check("声明式表格：标准 9.2 示例解析出列名、表头分组、表尾与右对齐（9.2 / 9.3）", () =>
        {
            var document = ParseStrict(DeclaredTableFixture);
            var html = HtmlRenderer.Render(document);
            var plain = PlainTextRenderer.Render(document);

            Require(html.Contains("colspan=\"2\"", StringComparison.Ordinal), "表头分组未渲染成 colspan=2");
            Require(html.Contains("text-align:right", StringComparison.Ordinal), "列 align=end 未生效");
            Require(plain.Contains("表1: 季度收入汇总", StringComparison.Ordinal), "表题未按「表N」编号");
            Require(plain.Contains("合计", StringComparison.Ordinal), "表尾行缺失");
            Require(plain.Contains("25.5%", StringComparison.Ordinal), "表尾单元格文本被改写");
            return "colspan2 / align=end / 表1 / 表尾 齐备";
        });

        runner.Check("声明式表格：跨行合并 v2，被占用位置不再书写（9.2.5）", () =>
        {
            var document = ParseStrict(DeclaredMergeFixture);
            var html = HtmlRenderer.Render(document);
            var plain = PlainTextRenderer.Render(document);

            Require(html.Contains("rowspan=\"2\"", StringComparison.Ordinal), "跨行合并未渲染成 rowspan=2");
            Require(plain.Contains("Q4", StringComparison.Ordinal), "被 v 占用后的下一行未渲染");
            return "rowspan=2，Line 4 只写两格仍成立";
        });

        runner.Check("兼容写法：围栏内直接写管道行仍按管道表读取（9.2.1 的已知偏差）", () =>
        {
            // 这条不是「按标准应该如此」，而是把**故意的放行**钉住：内置文档与旧稿都这么写，
            // 报 E_TABLE 会让它们整表消失。偏差与理由见《符合性声明》「已知偏差」。
            var strict = PrtParser.Parse(PipeBodyInTableFence, new PrtOptions { Strict = true });
            Require(!strict.HasErrors, "兼容写法不应报致命错误");

            var loaded = strict.Root.Children.OfType<TableBlock>().Single();
            Require(loaded.Table.ColumnCount == 2 && loaded.Table.BodyRows.Count == 1, "没能按管道表读出行列");

            // 同一份内容写成声明式就该有自己的列名与单元格寻址（这才是推荐写法）。
            var declared = PrtParser.Parse("::: table id=\"t3\"\n### 甲\n### 乙\n::body\nLine 1 :: 1 :: 2\n::: end table\n", new PrtOptions { Strict = true });
            Require(!declared.HasErrors, "声明式写法不应有错误");
            return "兼容写法 0 错误、2 列 1 行；声明式写法同样成立";
        });

        runner.Check("声明式表格：格数少于列数按 9.2.4 分档（严格整表错误）", () =>
        {
            const string text = "::: table id=\"t4\"\n### 甲\n### 乙\n::body\nLine 1 :: 只有一格\n::: end table\n";
            var document = PrtParser.Parse(text, new PrtOptions { Strict = true });
            Require(HasCode(document, "E_TABLE"), "格数不足未报 E_TABLE");
            return "1 格 / 应有 2 格 → E_TABLE";
        });

        runner.Check("声明式表格：列类型约束取值、表头不参与校验（9.2.6）", () =>
        {
            const string bad = "::: table id=\"t5\"\n### 数量 | type=Integer\n::body\nLine 1 :: 三件\n::: end table\n";
            var document = PrtParser.Parse(bad, new PrtOptions { Strict = true });
            Require(HasCode(document, "E_TYPE"), "非整数取值未报 E_TYPE");

            var ok = ParseStrict(DeclaredTableFixture);
            return "取值校验生效；表头「名称 ^2」不被当成 Decimal";
        });

        runner.Check("声明式表格：列引用显示列名、单元格引用显示取值（9.2.7）", () =>
        {
            var text = DeclaredTableFixture + "\n列：[[ref:t-rev.收入]]；格：[[ref:t-rev.收入#2]]\n";
            var plain = PlainTextRenderer.Render(ParseStrict(text));
            Require(plain.Contains("列：收入", StringComparison.Ordinal), "列引用未显示列名：" + plain);
            Require(plain.Contains("格：120", StringComparison.Ordinal), "单元格引用未显示取值：" + plain);
            return "列=收入，格=120";
        });
    }

    /// <summary>文档类型声明的错误形态、合法形态与上一代声明的兼容形态（5.2 / 21.4.5）。</summary>
    private static void RunDocumentHeaderCases(CaseRunner runner)
    {
        runner.Check("文档声明：缺失 / 小写 / 前置空行均报 E_DOCHEAD，合法声明不产生正文（5.2）", () =>
        {
            var missing = PrtParser.Parse("# 标题\n正文。\n", new PrtOptions { RequireDocumentHeader = true });
            Require(HasCode(missing, "E_DOCHEAD"), "缺首行声明未报 E_DOCHEAD");

            var lowercase = PrtParser.Parse("<DocType=drt>\n# 标题\n", new PrtOptions());
            Require(HasCode(lowercase, "E_DOCHEAD"), "小写声明未报 E_DOCHEAD");

            var padded = PrtParser.Parse(" <DocType=DRT>\n# 标题\n", new PrtOptions());
            Require(HasCode(padded, "E_DOCHEAD"), "声明前有空白未报 E_DOCHEAD");

            var spaced = PrtParser.Parse("<DocType = DRT>\n# 标题\n", new PrtOptions());
            Require(HasCode(spaced, "E_DOCHEAD"), "等号两侧带空白未报 E_DOCHEAD");

            var good = PlainTextRenderer.Render(PrtParser.Parse("<DocType=DRT>\n# 标题\n", new PrtOptions()));
            Require(!good.Contains("DocType", StringComparison.Ordinal), "合法声明漏进正文：" + good);
            return "缺 / 小写 / 带空白 / 等号带空白 各报一条；合法声明被跳过";
        });

        runner.Check("上一代声明 <DocType=PRT> 作为等价声明接受，并给一条升级提示（5.2 / 6.0）", () =>
        {
            var legacy = PrtParser.Parse("<DocType=PRT>\n# 标题\n正文。\n", new PrtOptions { RequireDocumentHeader = true });
            Require(!HasCode(legacy, "E_DOCHEAD"), "上一代声明被误报 E_DOCHEAD");
            Require(HasCode(legacy, "PRT0023"), "上一代声明未给升级提示");
            Require(!legacy.Diagnostics.HasErrors, "上一代声明不该产生错误级诊断");

            var rendered = PlainTextRenderer.Render(legacy);
            Require(!rendered.Contains("DocType", StringComparison.Ordinal), "上一代声明漏进正文：" + rendered);
            Require(rendered.Contains("正文", StringComparison.Ordinal), "上一代声明把正文吃掉了：" + rendered);
            return "PRT 头不报错、只提示；正文照常渲染";
        });

        runner.Check("诊断文本按 21.4.5 的单行样式（文件:行:列: 严重度 代码: 消息）", () =>
        {
            var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "E_NUM", "除数为零", 12, 5);
            var text = diagnostic.ToStandardText("示例.prt");
            AssertEqual("示例.prt:12:5: 错误 E_NUM: 除数为零", text, "标准诊断样式");

            var memory = diagnostic.ToStandardText();
            Require(memory.StartsWith("<内存>:12:5:", StringComparison.Ordinal), "内存文档未写作 <内存>：" + memory);
            return text;
        });
    }

    /// <summary>`::: table` 里塞管道表（无列声明）：声明式表格的典型误写。</summary>
    private const string PipeBodyInTableFence =
        "::: table id=\"t3\"\n| 甲 | 乙 |\n| - | - |\n| 1 | 2 |\n::: end table\n";

    private static PrtDocument ParseStrict(string text)
    {
        var document = PrtParser.Parse(text, new PrtOptions { Strict = true });
        if (document.HasErrors)
        {
            throw new InvalidOperationException("夹具存在解析错误：" + document.SortedDiagnostics[0].Format());
        }

        return document;
    }

    private static bool HasCode(PrtDocument document, string code) =>
        document.SortedDiagnostics.Any(d => string.Equals(d.Code, code, StringComparison.Ordinal));

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}


