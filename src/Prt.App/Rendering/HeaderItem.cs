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

/// <summary>文档头（标题 / 副标题 / 元信息行）。无任何元信息时不生成。</summary>
internal sealed class HeaderItem(PrtMetadata metadata) : VirtualItemBase
{
    public PrtMetadata Metadata { get; } = metadata;
}
