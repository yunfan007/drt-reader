using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 声明式表格解析器（标准 9.2：列声明 <c>###</c> + 行区 <c>::header</c>/<c>::body</c>/<c>::footer</c>
/// + 行 <c>Line 序号 [行标题] :: 单元格 …</c>）。
/// <para>
/// 与管道表的差别不是"另一种写法"，而是结构来源不同：列数由列声明决定、列有名有类型、
/// 合并写在内容末尾（<c>^N</c> / <c>vM</c>）、空位交给解析器。因此本解析器独立于
/// <see cref="TableParser"/>，只共用 <see cref="TableModel"/> 这层结果模型——渲染器不必知道表格是怎么写的。
/// </para>
/// </summary>
internal static partial class DeclaredTableParser
{
    /// <summary>内容末尾的合并标记：<c>^</c>/<c>v</c> 加可选数字，与内容之间至少一个空白（9.2.5）。</summary>
    private static readonly Regex MergeSuffix = new(@"\s([\^v])(\d{1,3})$", RegexOptions.Compiled);

    private static readonly HashSet<string> ColumnTypes = new(StringComparer.Ordinal)
    {
        "Text", "Integer", "Decimal", "Date", "Boolean", "List", "Map", "Object", "Pointer",
    };

    /// <summary>块体是否以列声明开头（有任意一行以 <c>### </c> 起）。</summary>
    public static bool LooksDeclared(IReadOnlyList<(string Text, int Line)> rows)
    {
        foreach (var row in rows)
        {
            if (row.Text.TrimStart().StartsWith("### ", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>解析声明式表格；结构不成立时返回 <c>null</c>（调用方据此不渲染表格本体）。</summary>
    public static TableModel? Parse(
        IReadOnlyList<(string Text, int Line)> rows,
        PrtOptions options,
        DiagnosticBag diagnostics)
    {
        var state = new ParseState(options, diagnostics);
        var declared = state.ReadColumns(rows);
        if (state.Columns.Count == 0)
        {
            state.Fail("声明式表格缺少列声明：块体首部应至少有一行 `### 列名`", rows.Count > 0 ? rows[0].Line : 1);
            return null;
        }

        if (state.Aborted)
        {
            return null;
        }

        state.ReadRowSpecs(rows, declared);
        if (state.Aborted)
        {
            return null;
        }

        var model = state.Build();
        return model;
    }

    /// <summary>一张表在一次解析中的可变状态：列声明、行规格、诊断出口。</summary>
}
