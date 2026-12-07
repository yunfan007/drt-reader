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

/// <summary>虚拟预览列表的项模型：项列表（全量）＋「可锚定块 → 项索引」映射。</summary>
internal sealed class VirtualPreviewModel
{
    public VirtualPreviewModel(IReadOnlyList<object> items, IReadOnlyDictionary<PrtBlock, int> blockToIndex)
    {
        Items = items;
        BlockToIndex = blockToIndex;
    }

    /// <summary>列表项全量集合（元素按需实例化，正是虚拟化的意义）。</summary>
    public IReadOnlyList<object> Items { get; }

    /// <summary>可锚定块 → 所在列表项索引（含顶层块与全部后代块）。</summary>
    public IReadOnlyDictionary<PrtBlock, int> BlockToIndex { get; }
}
