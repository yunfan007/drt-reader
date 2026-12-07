using System.Text;

namespace Prt.App.Services;

/// <summary>整行的「可视编辑」目标形态：给光标所在行换一种角色，不需要手打标记。</summary>
internal enum LineKind
{
    /// <summary>普通段落（去掉行首标记）。</summary>
    Plain,

    /// <summary>一级标题。</summary>
    Heading1,

    /// <summary>二级标题。</summary>
    Heading2,

    /// <summary>三级标题。</summary>
    Heading3,

    /// <summary>四级标题。</summary>
    Heading4,

    /// <summary>五级标题。</summary>
    Heading5,

    /// <summary>六级标题。</summary>
    Heading6,

    /// <summary>无序列表项。</summary>
    Bullet,

    /// <summary>有序列表项。</summary>
    Ordered,

    /// <summary>任务清单项。</summary>
    Task,

    /// <summary>引用行。</summary>
    Quote,

    /// <summary>包成代码块（整行变成三行围栏）。</summary>
    Code,
}
