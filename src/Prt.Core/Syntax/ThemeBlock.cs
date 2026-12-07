using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>自定义主题块（`::: theme`，标准 12.2，EXT）。仅覆盖附录 C 变量。</summary>
public sealed class ThemeBlock : PrtBlock
{
    public string? Name { get; set; }

    public string? Base { get; set; }

    public List<KeyValuePair<string, string>> Variables { get; } = new();
}
