using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

/// <summary>虚拟预览的列表项基类（模型侧标记类型，渲染由 <see cref="VirtualPreviewBuilder.RenderItem"/> 承担）。</summary>
internal abstract class VirtualItemBase
{
}
