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
}
