using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>列表条目的标记类型（§4.3 有序 / 无序 / 任务标记互换）。</summary>
internal enum ListMarkerKind
{
    /// <summary>无序标记（保留条目原有的 `-` / `*` / `+` 之一）。</summary>
    Bullet,

    /// <summary>有序标记（序号取该条目在列表中的位置，即"序号延续"）。</summary>
    Ordered,

    /// <summary>任务清单，未完成。</summary>
    TaskUnchecked,

    /// <summary>任务清单，已完成。</summary>
    TaskChecked,
}
