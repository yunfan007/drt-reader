using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Prt.App.Models;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 视图模式 / 缩放 / 折行与文档内导航（DocumentView 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class DocumentView : UserControl
{
    // ─────────────────────────────── 视图模式 / 缩放 ───────────────────────────────

    public void ApplyViewMode(ViewMode mode)
    {
        Mode = mode;

        switch (mode)
        {
            case ViewMode.EditorOnly:
                EditorColumn.Width = new GridLength(1, GridUnitType.Star);
                SplitterColumn.Width = new GridLength(0);
                PreviewColumn.Width = new GridLength(0);
                Preview.Visibility = Visibility.Collapsed;
                Splitter.Visibility = Visibility.Collapsed;
                Preview.ContextMenu = null;
                break;

            case ViewMode.PreviewOnly:
                EditorColumn.Width = new GridLength(0);
                SplitterColumn.Width = new GridLength(0);
                PreviewColumn.Width = new GridLength(1, GridUnitType.Star);
                Preview.Visibility = Visibility.Visible;
                Splitter.Visibility = Visibility.Collapsed;
                // 可视化模式：预览挂载完整的右键菜单（撤销/重做/剪切/复制/粘贴、
                // 选中行块、改行形态、插入框与全选，即源码栏旧菜单的全部能力）。
                Preview.ContextMenu = _previewContextMenu;
                break;

            default:
                EditorColumn.Width = new GridLength(1, GridUnitType.Star);
                SplitterColumn.Width = GridLength.Auto;
                PreviewColumn.Width = new GridLength(1, GridUnitType.Star);
                Preview.Visibility = Visibility.Visible;
                Splitter.Visibility = Visibility.Visible;
                // 分栏：左侧源码栏可手动写源码（右键仅文本编辑五项），右侧预览只读，不挂右键菜单。
                Preview.ContextMenu = null;
                break;
        }
    }

    /// <summary>
    /// 源码栏当前是否可见可用。<see cref="ViewMode.PreviewOnly"/>（可视化模式）只留预览，
    /// 源码栏宽度为 0——此时「跳到源码栏」只能改选区，不能抢焦点、更不能换视图模式。
    /// </summary>
    internal bool IsSourcePaneVisible => Mode != ViewMode.PreviewOnly;

    /// <summary>
    /// 请求切换视图模式，交给宿主统一应用。
    /// <para>
    /// 宿主（<see cref="MainWindow"/>）除列宽外还要同步菜单勾选、工具栏切换按钮与状态栏文字；
    /// 视图自己直接调 <see cref="ApplyViewMode"/> 会留下「工具栏说可视化、界面却是分栏」的不一致。
    /// 无宿主时（自检 / 单独嵌入）退回本视图直接生效。
    /// </para>
    /// </summary>
    private void RequestViewMode(ViewMode mode)
    {
        if (ViewModeRequested is { } handler)
        {
            handler.Invoke(this, mode);
            return;
        }

        ApplyViewMode(mode);
    }

    /// <summary>自检用：等价于宿主把视图切到指定模式（无宿主时直接生效，与真实路径同一条）。</summary>
    internal void SetViewModeForTest(ViewMode mode) => RequestViewMode(mode);

    public void SetZoom(double zoom)
    {        _zoom = Math.Clamp(zoom, 0.5d, 3d);
        Editor.FontSize = BaseEditorFontSize * _zoom;
        Preview.LayoutTransform = Math.Abs(_zoom - 1d) < 0.001
            ? Transform.Identity
            : new ScaleTransform(_zoom, _zoom);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleWordWrap()
    {
        var wrap = Editor.TextWrapping != TextWrapping.Wrap;
        Editor.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Editor.HorizontalScrollBarVisibility = wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ─────────────────────────────── 导航 ───────────────────────────────

    /// <summary>把编辑器光标定位到指定逻辑行列（用于诊断面板跳转）。</summary>
    public void NavigateTo(int line, int column)
    {
        var index = Math.Clamp(TextNavigation.ToIndex(Editor.Text, line, column), 0, Editor.Text.Length);

        // 可视化模式：源码栏不可见，既不改视图模式、也不给隐藏的源码栏抢焦点，
        // 改为把该行所属的块滚进预览——「跳转」得有看得见的反馈。
        if (!IsSourcePaneVisible)
        {
            Editor.Select(index, 0);
            ScrollPreviewToSourceLine(line);
            return;
        }

        if (Mode == ViewMode.EditorOnly)
        {
            // 源码栏可见但预览被收起：要呈现源码 / 块位置就得把预览要回来，
            // 经由宿主切换，菜单与工具栏的勾选才会一起更新。
            RequestViewMode(ViewMode.Split);
        }

        Editor.Focus();
        Editor.CaretIndex = index;
        ScrollEditorGuarded(line);
        Editor.Select(index, 0);
    }

    /// <summary>在预览中滚动到指定源块的位置（用于目录与交叉引用跳转）。</summary>
    public void ScrollToBlock(PrtBlock? block)
    {
        if (block is null)
        {
            return;
        }

        if (Mode == ViewMode.EditorOnly)
        {
            // 源码栏可见但预览被收起：要呈现源码 / 块位置就得把预览要回来，
            // 经由宿主切换，菜单与工具栏的勾选才会一起更新。
            RequestViewMode(ViewMode.Split);
        }

        // 虚拟预览（M2a）：块 → 列表项索引，ScrollIntoView 负责先实现后滚动。
        if (_anchorIndex.TryGetValue(block, out var index))
        {
            _programmaticScroll = true;
            try
            {
                Preview.ScrollToIndex(index);
            }
            finally
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => _programmaticScroll = false));
            }
        }
    }
}
