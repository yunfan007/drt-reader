using Prt.Core.Structure;

namespace Prt.Core.Syntax;

/// <summary>未知块类型：按标准 14.4 在宽松模式下降级为纯文本，严格模式报错。</summary>
public sealed class UnknownBlock : PrtBlock
{
    public string TypeName { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;
}
