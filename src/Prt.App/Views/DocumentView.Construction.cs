using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Perisc.Safety;
using Prt.App.Models;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Export;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;


namespace Prt.App.Views;

/// <summary>DocumentView 的构造与事件挂钩（partial；只做位置迁移）。</summary>
public partial class DocumentView : UserControl
{
    public DocumentView(DocumentTab tab)
    {
        Tab = tab;
        InitializeComponent();

        _debounce = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(280),
        };
        _debounce.Tick += OnDebounceTick;

        // 注意：编辑器文本不在构造时同步赋值（见 LoadText——大文本改分帧填充）。
        // 构造完成、标签加入视觉树前由 MainWindow 调 view.LoadText(model.Text) 填内容，
        // 避免把超大源码一次性塞进 TextBox 让打开瞬间卡死。
        Editor.TextChanged += OnEditorTextChanged;
        Editor.SelectionChanged += OnEditorSelectionChanged;
        Editor.PreviewKeyDown += OnEditorPreviewKeyDown;

        // 虚拟预览：单击 → 定位源码；双击 → 就地编辑该块（滚动锁定式，见 DocumentView.PreviewEdit.cs）。
        //
        // 列表项容器（ListBoxItem）会在冒泡的 MouseLeftButtonDown 上标记 e.Handled，
        // 导致 MouseDoubleClick 永不触发，所以双击不能用 MouseDoubleClick。
        // 这里统一走「隧道 / 冒泡」层级的鼠标事件（PreviewMouseDown / MouseUp），
        // 它们在 WPF 中保证会经过 Preview（VirtualPreview 根），比直接事件更稳；
        // 同时用 handledEventsToo=true 避免被 ListBoxItem 或块内控件截断。
        Preview.AddHandler(
            PreviewMouseDownEvent,
            new MouseButtonEventHandler(OnPreviewMouseDown),
            handledEventsToo: true);

        // 单击抬起：左键抬起时同步源码栏位置与高亮。
        Preview.AddHandler(
            MouseUpEvent,
            new MouseButtonEventHandler(OnPreviewMouseUp),
            handledEventsToo: true);

        // 右键抬起前：在隧道阶段先记下落点，供随后弹出的 ContextMenu 使用。
        Preview.AddHandler(
            PreviewMouseUpEvent,
            new MouseButtonEventHandler(OnPreviewMouseRightButtonUp),
            handledEventsToo: true);

        // P2 余项（⑧ 拖放重排）：左键按下记起点、移动超阈值起拖；
        // 落点判定与移动语义在 DocumentView.BlockDragDrop.cs（那部分可自检，事件层只做转发）。
        Preview.AllowDrop = true;
        Preview.AddHandler(
            PreviewMouseDownEvent,
            new MouseButtonEventHandler(OnPreviewMouseDownForDrag),
            handledEventsToo: true);
        Preview.AddHandler(
            PreviewMouseMoveEvent,
            new MouseEventHandler(OnPreviewMouseMoveForDrag),
            handledEventsToo: true);
        Preview.AddHandler(DragOverEvent, new DragEventHandler(OnPreviewDragOver), handledEventsToo: true);
        Preview.AddHandler(DropEvent, new DragEventHandler(OnPreviewDrop), handledEventsToo: true);

        // P5（§4.8 第 3 行）：查找内容 / 大小写开关一变就重算命中并重上色。
        FindBox.TextChanged += OnFindCriteriaChanged;
        MatchCaseBox.Checked += OnFindCriteriaChanged;
        MatchCaseBox.Unchecked += OnFindCriteriaChanged;

        BuildPreviewContextMenu();

        BuildEditorContextMenu();

        Loaded += OnLoaded;
    }
}
