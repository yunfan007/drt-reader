using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Rendering.EditSurface;

/// <summary>编辑面承载的内容种类（决定提交时走哪条写回路径）。</summary>
internal enum EditSurfaceKind
{
    /// <summary>富文本：行内标记随编辑联动，提交时投影 → 写回标记。</summary>
    RichText,

    /// <summary>
    /// 逐字内容（代码块 / 公式块）：内容不解析行内标记，提交时原样写回围栏之间。
    /// <para>若走富文本路径，代码里的 `*`、`[`、`\` 会被加上反斜杠——代码就改坏了。</para>
    /// </summary>
    Verbatim,

    /// <summary>
    /// 纯文本标题（章节标题、插图题注）：这些文字在源码里是块头的参数值或自由文本，
    /// 不是行内标记，因此同样不做转义；写回时只替换那段文本本身。
    /// </summary>
    PlainTitle,
}
