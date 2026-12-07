using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>拖放的落点语义（P2 余项 ⑧）。</summary>
internal enum BlockDropPlacement
{
    /// <summary>落在目标块**上方**（同级）。</summary>
    Before,

    /// <summary>落在目标块**下方**（同级）。</summary>
    After,

    /// <summary>落进目标块**内部**（目标必须是容器 / 列表条目）。</summary>
    Inside,
}
