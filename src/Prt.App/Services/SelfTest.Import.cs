using System.Linq;
using Prt.App.Views;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Import;
using Prt.Core.Syntax;

namespace Prt.App.Services;

/// <summary>自检用例组：HTML → DRT 导入（<see cref="SelfTest"/> 的 partial）。</summary>
internal static partial class SelfTest
{
    private static void RunHtmlImportCases(CaseRunner runner)
    {
        runner.Check("HTML 导入：文档头、标题去重与块级结构", () => HtmlImportCase1());
        runner.Check("HTML 导入：列表紧排、嵌套、引用与表格", () => HtmlImportCase2());
        runner.Check("HTML 导入：行内格式、实体与危险块丢弃", () => HtmlImportCase3());
        runner.Check("HTML 导入：表格合并（colspan / rowspan）", () => HtmlImportCase5());
    }

    /// <summary>用例 1：输出必带文档头；title 与首个 h1 相同不重复；标题 / 段落 / div / hr / pre 正确成块。</summary>
    private static string HtmlImportCase1()
    {
        const string html = """
            <html><head><title>季度报告</title><style>p{color:red}</style></head><body>
            <h1>季度报告</h1><h2>概览</h2><p>第一段<br>第二行</p>
            <div>块一</div><div>块二</div><hr>
            <pre><code>if (a &lt; b) {
              x++;
            }</code></pre></body></html>
            """;
        var prt = HtmlImporter.Convert(html);
        if (!prt.StartsWith("<DocType=DRT>\n\n", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("输出首行必须是 <DocType=DRT> 文档声明：\n" + prt);
        }

        var heading = prt.IndexOf("# 季度报告", StringComparison.Ordinal);
        if (heading < 0 || heading != prt.LastIndexOf("# 季度报告", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("title 与首个 h1 相同应只保留一个一级标题：\n" + prt);
        }

        RequireContains(prt, "## 概览\n\n第一段\n第二行");
        RequireContains(prt, "块一\n\n块二");
        RequireContains(prt, "---");
        RequireContains(prt, "```\nif (a < b) {\n  x++;\n}\n```");
        if (prt.Contains("color:red", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("style 块内容必须丢弃：\n" + prt);
        }

        return "文档头、标题去重、换行段落、div 分块、分隔线、代码围栏均正确";
    }

    /// <summary>用例 2：列表项紧排不空行；嵌套列表缩进且顺序在外层项之后；引用逐行加前缀；表格转管道表。</summary>
    private static string HtmlImportCase2()
    {
        const string html = """
            <body><p>前文</p>
            <ul><li>甲</li><li>乙<ul><li>乙一</li><li>乙二</li></ul></li></ul>
            <ol><li>一</li><li>二</li></ol>
            <blockquote><p>引用一</p><p>引用二</p></blockquote>
            <table><tr><th>名</th><th>值</th></tr><tr><td>a|b</td><td>1</td></tr></table></body>
            """;
        var prt = HtmlImporter.Convert(html);
        RequireContains(prt, "前文\n\n- 甲\n- 乙\n  - 乙一\n  - 乙二\n\n1. 一\n2. 二\n\n> 引用一\n> 引用二");
        RequireContains(prt, "| 名 | 值 |\n| :-- | :-- |\n| a\\|b | 1 |");

        var document = PrtParser.Parse(prt, new PrtOptions { RequireDocumentHeader = true });
        if (document.HasErrors)
        {
            var first = document.SortedDiagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
            throw new InvalidOperationException("导入结果解析出错：" + first.Format() + "\n" + prt);
        }

        return "无序 / 嵌套 / 有序列表紧排，引用合并为连续引用行，表格转管道表并可解析";
    }

    /// <summary>用例 3：行内格式、链接图片、常见与数字实体；script/style/注释与越界实体安全处理。</summary>
    private static string HtmlImportCase3()
    {
        const string html = """
            <body><p><strong>粗</strong>和<em>斜</em>、<del>删</del>、<mark>亮</mark>、
            <code>x &lt; y</code>、<a href="https://example.com/a?x=1&amp;y=2">链接</a>、<img src="pic.png" alt="图"></p>
            <script>alert(1)</script><style>.x{}</style><!-- 注释 -->
            <p>&copy; 2026 &#x4E2D; &#20013; &nbsp;&mdash; &#99999999; &unknown;</p></body>
            """;
        var prt = HtmlImporter.Convert(html);
        RequireContains(prt, "**粗**和*斜*、~~删~~、==亮==、");
        RequireContains(prt, "`x < y`、[链接](https://example.com/a?x=1&y=2)、![图](pic.png)");
        RequireContains(prt, "© 2026 中 中 — &#99999999; &unknown;");
        if (prt.Contains("alert(1)", StringComparison.Ordinal)
            || prt.Contains(".x{}", StringComparison.Ordinal)
            || prt.Contains("注释", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("script / style / 注释必须丢弃：\n" + prt);
        }

        return "行内标记、链接图片、命名与数字实体均正确，危险块与越界实体不崩溃";
    }

    /// <summary>用例 5：HTML 表格的 colspan / rowspan 转为管道表 `++` / `^^` 合并，且解析模型保留跨度。</summary>
    private static string HtmlImportCase5()
    {
        const string html = """
            <body><table>
            <tr><th>地区</th><th>Q1</th><th>Q2</th></tr>
            <tr><td rowspan="2">华东</td><td colspan="2">上半年合计</td></tr>
            <tr><td>80</td><td>90</td></tr>
            <tr><td colspan="2" rowspan="2">备注</td><td>说明</td></tr>
            <tr><td>尾</td></tr>
            </table></body>
            """;
        var prt = HtmlImporter.Convert(html);
        RequireContains(prt, "| 地区 | Q1 | Q2 |\n| :-- | :-- | :-- |\n| 华东 | 上半年合计 | ++ |\n| ^^ | 80 | 90 |");
        RequireContains(prt, "| 备注 | ++ | 说明 |\n| ^^ |  | 尾 |");

        var document = PrtParser.Parse(prt, new PrtOptions { RequireDocumentHeader = true });
        if (document.HasErrors)
        {
            var first = document.SortedDiagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
            throw new InvalidOperationException("合并表格导入解析出错：" + first.Format() + "\n" + prt);
        }

        var table = document.Root.Children.OfType<PipeTableBlock>().Single().Table;
        var region = table.BodyRows[0].Cells[0];
        var half = table.BodyRows[0].Cells[1];
        var note = table.BodyRows[2].Cells[0];
        if (table.ColumnCount != 3
            || table.BodyRows.Count != 4
            || region.RowSpan != 2
            || half.ColumnSpan != 2
            || note.ColumnSpan != 2
            || note.RowSpan != 2)
        {
            throw new InvalidOperationException(
                $"合并跨度未保留：列={table.ColumnCount} 行={table.BodyRows.Count} 地区={region.RowSpan} 上半年={half.ColumnSpan} 备注={note.ColumnSpan}x{note.RowSpan}");
        }

        return "colspan / rowspan 转为 ++ / ^^，解析后跨度保留且 0 错误（含 2×2 合并）";
    }

    /// <summary>用例 4：菜单导入路径落到新标签——未命名、标脏、带标题星号且正文可严格解析。</summary>
    private static string HtmlImportCase4()
    {
        var window = new MainWindow();
        try
        {
            var entry = window.ImportHtmlForTest(
                "<html><head><title>导入测试</title></head><body><h1>导入测试</h1><p>正文</p><ul><li>条目</li></ul></body></html>");
            if (!entry.Model.IsDirty || !entry.Model.IsUntitled || entry.Model.FilePath is not null)
            {
                throw new InvalidOperationException("HTML 导入应生成未落盘且标脏的新标签");
            }

            if (!ReferenceEquals(window.ActiveEntryForTest, entry))
            {
                throw new InvalidOperationException("导入完成后应激活新标签");
            }

            if (!entry.HeaderText.Text.EndsWith('*')
                || !entry.HeaderText.Text.StartsWith("未命名-", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("导入标签标题应带星号：" + entry.HeaderText.Text);
            }

            if (!entry.View.Text.StartsWith("<DocType=DRT>", StringComparison.Ordinal)
                || !entry.View.Text.Contains("条目", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("导入标签正文不是预期的 PRT：\n" + entry.View.Text);
            }

            var document = PrtParser.Parse(entry.View.Text, new PrtOptions { RequireDocumentHeader = true });
            if (document.HasErrors)
            {
                var first = document.SortedDiagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
                throw new InvalidOperationException("导入标签正文严格解析出错：" + first.Format());
            }

            entry.View.MarkClean();
        }
        finally
        {
            window.Close();
        }

        return "新标签未命名、标脏并显示星号，正文带文档头且严格解析 0 错误";
    }

    private static void RequireContains(string text, string expected)
    {
        if (!text.Contains(expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"导入结果缺少片段：\n{expected}\n实际输出：\n{text}");
        }
    }
}