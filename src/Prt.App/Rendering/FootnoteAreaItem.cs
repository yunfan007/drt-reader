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

/// <summary>脚注区（有脚注时追加为最后一个列表项）。</summary>
internal sealed class FootnoteAreaItem(PrtDocument document) : VirtualItemBase
{
    public PrtDocument Document { get; } = document;
}
