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

/// <summary>整篇目录（<c>[[contents]]</c> 独占段落）。</summary>
internal sealed class TocItem(ContentsInline contents) : VirtualItemBase
{
    public ContentsInline Contents { get; } = contents;
}
