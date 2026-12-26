using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Prt.App.Services;
using Microsoft.Win32;
using StructLayoutKind = System.Runtime.InteropServices.LayoutKind;

namespace Prt.App.Views;

// 窗口级快捷键与关闭（MainWindow 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class MainWindow : Window
{
    // ─────────────────────────────── 窗口级快捷键与关闭 ───────────────────────────────

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e) =>
        RunGuarded(nameof(OnWindowPreviewKeyDown), async () =>
        {
            // F1：打开内置教程（不需要 Ctrl）。
            if (e.Key == Key.F1 && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                OnOpenTutorialClick(this, new RoutedEventArgs());
                return;
            }

            // F3 / Shift+F3：继续查找下一处 / 上一处（源码栏与可视化模式同一语义；查找条没开时给出提示）。
            if (e.Key == Key.F3
                && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)
            {
                e.Handled = true;
                ActiveView?.FindFromShortcut((Keyboard.Modifiers & ModifierKeys.Shift) == 0);
                return;
            }

            // F8 / Shift+F8：下一条 / 上一条诊断（到头回绕），焦点跟着跳到对应位置。
            if (e.Key == Key.F8
                && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)
            {
                e.Handled = true;
                NavigateProblem((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
                return;
            }

            // Ctrl+Tab / Ctrl+Shift+Tab 与 Ctrl+PageDown / Ctrl+PageUp：循环切换标签页。
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0
                && e.Key == Key.Tab
                && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                e.Handled = true;
                SwitchTab((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
                return;
            }

            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.PageDown or Key.PageUp)
            {
                e.Handled = true;
                SwitchTab(e.Key == Key.PageDown ? 1 : -1);
                return;
            }

            // Alt+↑ / Alt+↓：源码栏移动**行**，可视化模式移动**块**（P6：逐条对齐的落点差异）。
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0
                && (Keyboard.Modifiers & ModifierKeys.Control) == 0
                && e.Key is Key.Up or Key.Down)
            {
                e.Handled = true;
                ActiveView?.MoveCurrentUnit(e.Key == Key.Up ? -1 : 1);
                return;
            }

            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            {
                // Tab / Shift+Tab：整块提高 / 降低层级（可视化模式里"拖进 / 拖出容器"的键盘等价物）。
                // 焦点落在文本框里时不接管——那里的 Tab 属于文本控件自己（在就地编辑面里输入制表符）。
                // P2：有块选区时作用于**选中的块**，没有选区时退回"最后点击的块"。
                if (e.Key == Key.Tab
                    && (Keyboard.Modifiers & ModifierKeys.Alt) == 0
                    && !IsTextEditingFocus()
                    && ActiveView is DocumentView tabView
                    && tabView.TryIndentBlockSelection((Keyboard.Modifiers & ModifierKeys.Shift) == 0))
                {
                    e.Handled = true;
                    return;
                }

                // P2 块选区：Delete 删除选中块（连同各自子树）、Esc 取消选中。
                // 只在焦点确在当前文档视图内时生效——避免在目录树 / 工具栏上按 Delete 就删掉正文。
                if (!e.Handled
                    && !IsTextEditingFocus()
                    && IsFocusInActiveDocument()
                    && ActiveView is DocumentView selectionView)
                {
                    if (e.Key == Key.Delete && selectionView.DeleteSelectedBlocks())
                    {
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape && selectionView.ClearBlockSelection())
                    {
                        e.Handled = true;
                    }
                }

                return;
            }

            // P2 块选区：焦点不在文本框里时，Ctrl+C / X / V 作用于**选中的块**；
            // 在文本框里时归控件自己的剪贴板（源码栏、查找框、就地编辑面各自处理）。
            if (!IsTextEditingFocus()
                && IsFocusInActiveDocument()
                && ActiveView is DocumentView blockView
                && blockView.SelectedBlockCount > 0)
            {
                switch (e.Key)
                {
                    case Key.C:
                        e.Handled = blockView.CopySelectedBlocks();
                        break;

                    case Key.X:
                        e.Handled = blockView.CutSelectedBlocks();
                        break;

                    case Key.V:
                        e.Handled = blockView.PasteAfterSelectedBlocks();
                        break;
                }

                if (e.Handled)
                {
                    return;
                }
            }

            var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            switch (e.Key)
            {
                case Key.N:
                    e.Handled = true;
                    NewDocument();
                    break;

                case Key.OemComma:
                    e.Handled = true;
                    OnSettingsClick(this, new RoutedEventArgs());
                    break;

                case Key.P:
                    e.Handled = true;
                    PrintActiveDocument();
                    break;

                case Key.O:
                    e.Handled = true;
                    await OpenFilesAsync();
                    break;

                case Key.S when shift:
                    e.Handled = true;
                    await SaveActiveAsync(forceDialog: true);
                    break;

                case Key.S:
                    e.Handled = true;
                    await SaveActiveAsync(forceDialog: false);
                    break;

                case Key.W:
                    e.Handled = true;
                    CloseActiveTab();
                    break;

                case Key.F when shift:
                    e.Handled = true;
                    ActiveView?.ShowSourceFind();
                    break;

                case Key.F:
                    e.Handled = true;
                    ActiveView?.ShowFind(replace: false);
                    break;

                case Key.H:
                    e.Handled = true;
                    ActiveView?.ShowFind(replace: true);
                    break;

                // Ctrl+Shift+M：开关诊断面板（对齐 VS 的「错误列表」肌肉记忆）。
                case Key.M when shift:
                    e.Handled = true;
                    ToggleProblemsPanel();
                    break;

                case Key.L:
                    e.Handled = true;
                    // P6：源码栏选中光标所在**行**，可视化模式选中**块**（同一按键、语义对齐）。
                    ActiveView?.SelectCurrentUnit();
                    break;

                // Ctrl+A：源码栏归文本框自己（文本全选）；焦点不在文本框里时是可视化模式的"全选块"。
                case Key.A when !IsTextEditingFocus() && IsFocusInActiveDocument():
                    e.Handled = true;
                    if (ActiveView is DocumentView allView)
                    {
                        allView.SelectAllBlocks();
                    }

                    break;

                // Ctrl+Z / Ctrl+Y：撤销 / 重做。
                // 焦点落在文本控件里时**不接管**——源码栏、查找框、就地编辑面各有各的撤销栈，
                // 由控件内建命令处理（接管会把"撤销这次输入"变成"撤销整篇的上一处替换"）。
                // 焦点在预览上时（可视化模式的常态）交给当前文档的编辑器：因此可视化模式下
                // 也能用同一组快捷键撤销刚才那次提交——与源码栏的键盘体验一致。
                case Key.Z when !IsTextEditingFocus():
                    e.Handled = true;
                    ActiveView?.Undo();
                    break;

                case Key.Y when !IsTextEditingFocus():
                    e.Handled = true;
                    ActiveView?.Redo();
                    break;

                case Key.OemPlus:
                case Key.Add:
                    e.Handled = true;
                    Zoom(+0.1d);
                    break;

                case Key.OemMinus:
                case Key.Subtract:
                    e.Handled = true;
                    Zoom(-0.1d);
                    break;

                case Key.D0:
                case Key.NumPad0:
                    e.Handled = true;
                    Zoom(0d);
                    break;
            }
        });

    /// <summary>
    /// 当前键盘焦点是否落在文本编辑控件里（源码栏、查找框、就地富文本编辑面、就地源码编辑框…）。
    /// <para>
    /// 用于决定 <c>Ctrl+Z/Y</c> 归谁：在这些控件里时归控件自己的撤销栈（内建命令），
    /// 在预览等非文本控件上时才由窗口接管、转给当前文档的编辑器。
    /// </para>
    /// </summary>
    private static bool IsTextEditingFocus()
    {
        for (DependencyObject? current = Keyboard.FocusedElement as DependencyObject;
             current is not null;)
        {
            if (current is System.Windows.Controls.Primitives.TextBoxBase or DrtSourceEditor)
            {
                return true;
            }

            current = current is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    /// <summary>
    /// 当前键盘焦点是否落在**当前文档视图**内（预览、源码栏、编辑面都算）。
    /// <para>
    /// 块选区的快捷键（Delete / Ctrl+C·X·V）只在焦点确在文档里时接管：
    /// 否则在目录树、工具栏或对话框上按 Delete 也会删掉正文——那是最不该有的误删路径。
    /// </para>
    /// </summary>
    private bool IsFocusInActiveDocument()
    {
        if (ActiveView is not DependencyObject view)
        {
            return false;
        }

        for (DependencyObject? current = Keyboard.FocusedElement as DependencyObject;
             current is not null;)
        {
            if (ReferenceEquals(current, view))
            {
                return true;
            }

            current = current is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    /// <summary>关闭已确认（保存流程在异步中完成过一轮，二次进入时直接放行）。</summary>
    private bool _closeConfirmed;

    private void OnWindowClosing(object sender, CancelEventArgs e) =>
        RunGuarded(nameof(OnWindowClosing), async () =>
        {
            // 无论最终是否取消关闭，都先记下当前会话（下次启动恢复）。
            SaveSession();

            if (_closeConfirmed)
            {
                return;
            }

            var dirty = _entries.Where(entry => entry.Model.IsDirty).ToList();
            if (dirty.Count == 0)
            {
                return;
            }

            var result = MessageBox.Show(
                this,
                $"有 {dirty.Count} 个文档存在未保存的修改。\n\n" +
                "选择「是」逐个保存；「否」放弃修改并退出；「取消」返回继续编辑。",
                "DRT 阅读器",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            // 逐个保存要等安全模块裁决，而裁决是异步的——本事件本身是同步的，
            // 没法"边等边决定要不要取消"。WPF 的既有解法就是先取消本次关闭，
            // 等异步流程跑完再主动关一次；这也是本处理器需要 await 的原因
            // （await 的载体是 RunGuarded，见 MainWindow.Guard.cs）。
            // e.Cancel 必须在第一个 await 之前设置：await 之后事件早已处理完毕。
            e.Cancel = true;

            if (await SaveAllDirtyAsync(dirty))
            {
                _closeConfirmed = true;
                Close();
            }
        });

    /// <summary>逐个保存所有有修改的标签；全部成功返回 true。</summary>
    private async Task<bool> SaveAllDirtyAsync(List<TabEntry> dirty)
    {
        foreach (var entry in dirty)
        {
            var path = entry.Model.FilePath;
            if (string.IsNullOrEmpty(path))
            {
                var dialog = new SaveFileDialog
                {
                    Filter = FileService.Filter,
                    DefaultExt = FileService.DefaultExtension,
                    Title = "保存 PRT 文档",
                    FileName = entry.Model.Title + FileService.DefaultExtension,
                };

                if (dialog.ShowDialog(this) != true || !await SaveEntryAsync(entry, dialog.FileName))
                {
                    return false;
                }
            }
            else if (!await SaveEntryAsync(entry, path))
            {
                return false;
            }
        }
        return true;
    }
}
