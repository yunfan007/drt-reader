using System.Text;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>块级插入的位置（P2「插入位置四选一」）。</summary>
internal enum BlockInsertPosition
{
    /// <summary>在块**上方**（同级、落在块所在容器内）。</summary>
    Above,

    /// <summary>在块**下方**（同级、落在块所在容器内）。</summary>
    Below,

    /// <summary>在**所在容器的末尾**（顶层块就是文档末尾）。</summary>
    End,

    /// <summary>插到**该块内部**（该块必须是容器）。</summary>
    Inside,
}
