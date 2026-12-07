using System.Text;

namespace Prt.App.Services;

/// <summary>插入片段的形态，决定「包裹选区」与「空行插入」的行为差异。</summary>
internal enum SnippetShape
{
    /// <summary>围栏 / 整块：开始行 + 内容 + 结束行，自成一段。</summary>
    Block,

    /// <summary>行前缀：给选区每一行加前缀（引用块、列表项）。</summary>
    LinePrefix,

    /// <summary>行内包裹：选区前后各加一段标记（加粗、斜体、行内代码等）。</summary>
    InlineWrap,
}
