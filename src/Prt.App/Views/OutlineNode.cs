using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Prt.App.Models;
using Prt.App.Services;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using StructLayoutKind = System.Runtime.InteropServices.LayoutKind;

namespace Prt.App.Views;

/// <summary>侧边栏大纲的绑定节点：目录条目的轻量视图模型（配合虚拟化 TreeView 使用）。</summary>
public sealed class OutlineNode
{
    /// <summary>显示文本（编号 + 标题）。</summary>
    public string Header { get; init; } = string.Empty;

    /// <summary>层级（从 1 起）。</summary>
    public int Level { get; init; }

    /// <summary>是否为 section 块（加粗显示）。</summary>
    public bool IsSection { get; init; }

    /// <summary>占位节点（无标题层级时的空态），渲染为禁用。</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>对应的源块；null 表示不可跳转（占位节点）。</summary>
    public PrtBlock? Source { get; init; }

    /// <summary>展开状态（TwoWay 绑定到 TreeViewItem.IsExpanded；虚拟化回收后仍能还原）。</summary>
    public bool IsExpanded { get; set; }

    /// <summary>子节点；占位节点为空集合（无展开箭头）。</summary>
    public List<OutlineNode> Children { get; init; } = new();
}
