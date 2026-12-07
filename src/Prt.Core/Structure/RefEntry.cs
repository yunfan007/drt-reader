using Prt.Core.Syntax;

namespace Prt.Core.Structure;

/// <summary>`::: refs` 块中的一条登记项（标准 9.4）。</summary>
public sealed class RefEntry
{
    /// <summary>别名，成为新的注册键。</summary>
    public string Alias { get; set; } = string.Empty;

    /// <summary>目标 ID（可含转义 `\|`）。</summary>
    public string TargetId { get; set; } = string.Empty;

    /// <summary>默认显示名；为空时 `[[ref]]` 显示目标自动编号、`{…}` 显示别名本身。</summary>
    public string? DefaultDisplay { get; set; }

    public int Line { get; set; } = 1;

    public int Column { get; set; } = 1;
}
