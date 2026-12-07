using Prt.Core.Syntax;

namespace Prt.Core.Structure;

/// <summary>引用目标（标准 9.4 的引用注册表条目）。</summary>
public sealed class ReferenceTarget
{
    public ReferenceTarget(string key, ReferenceTargetKind kind)
    {
        Key = key;
        Kind = kind;
    }

    /// <summary>注册键（目标 id、术语名或别名）。</summary>
    public string Key { get; }

    /// <summary>目标种类。</summary>
    public ReferenceTargetKind Kind { get; }

    /// <summary>目标块（别名条目可能为空，需经 <see cref="SourceId"/> 二次解析）。</summary>
    public IReferenceable? Block { get; set; }

    /// <summary>别名指向的目标 id。</summary>
    public string? SourceId { get; set; }

    /// <summary>注册显示名（来自 `::: refs` 的 `| 默认显示名`）。</summary>
    public string? DisplayName { get; set; }

    /// <summary>术语定义（来自 `meta.glossary`），用于 `{术语}` 的悬停浮层。</summary>
    public string? Definition { get; set; }

    /// <summary>该键是否为显式登记的别名。</summary>
    public bool IsAlias => SourceId is not null && Block is null;
}
