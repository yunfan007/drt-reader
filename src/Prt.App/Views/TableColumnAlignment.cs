using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>表格列的对齐值（§4.4 对齐行 `:--` / `:-:` / `--:`）。</summary>
internal enum TableColumnAlignment
{
    /// <summary>左对齐 `:--`。</summary>
    Left,

    /// <summary>居中 `:-:`。</summary>
    Center,

    /// <summary>右对齐 `--:`。</summary>
    Right,
}
