namespace Prt.Core.Editing;

/// <summary>
/// 可编辑行内格式的位标志（《PRT 标准》第 7 章）。
/// <para>
/// 取值与「可视化编辑」的编辑面一一对应：编辑面里能用快捷键/工具栏表达的格式，
/// 才有资格出现在这里。未能表达的（交叉引用、脚注、目录、插图等）一律走
/// <see cref="EditInlineKind.Token"/>，不做成格式标志。
/// </para>
/// </summary>
[Flags]
public enum InlineFormat
{
    /// <summary>无格式。</summary>
    None = 0,

    /// <summary>加粗 `**x**`。</summary>
    Bold = 1 << 0,

    /// <summary>斜体 `*x*`。</summary>
    Italic = 1 << 1,

    /// <summary>删除线 `~~x~~`。</summary>
    Strike = 1 << 2,

    /// <summary>高亮 `==x==`。</summary>
    Highlight = 1 << 3,

    /// <summary>下划线 `+x+`。</summary>
    Underline = 1 << 4,

    /// <summary>上标 `^x^`。</summary>
    Superscript = 1 << 5,

    /// <summary>下标 `~x~`。</summary>
    Subscript = 1 << 6,

    /// <summary>行内代码 `` `x` ``；与其它格式互斥（代码内容不解析任何标记）。</summary>
    Code = 1 << 7,
}
