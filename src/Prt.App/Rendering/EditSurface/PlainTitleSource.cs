using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Rendering.EditSurface;

/// <summary>纯文本标题的**来源**（决定写回时改写块头的哪一处）。</summary>
internal enum PlainTitleSource
{
    /// <summary>`title="…"` 参数；不存在时回退到块头类型名之后的自由文本（章节标题用）。</summary>
    TitleParameterOrFreeText,

    /// <summary>`caption="…"` 参数（插图题注用）；不存在即拒绝，不猜测来源。</summary>
    CaptionParameter,
}
