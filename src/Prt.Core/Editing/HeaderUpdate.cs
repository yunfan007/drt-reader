using System.Text;
using Prt.Core.Parsing;
using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>块头行上的一处改写意图（属性面板回写用）。</summary>
/// <param name="Name">参数名（与解析器一致，大小写不敏感）。</param>
/// <param name="Value">新值；<c>null</c> 表示删除该参数。</param>
/// <param name="AsBareFlag">
/// 是否写成裸标志（`toc` / `bold`）而不是 `名="值"`。
/// <para>PRT 里标志参数既有裸名写法也有 `=true` 写法（标准 8.2），保持原风格能让 diff 更小。</para>
/// </param>
public readonly record struct HeaderUpdate(string Name, string? Value, bool AsBareFlag = false);
