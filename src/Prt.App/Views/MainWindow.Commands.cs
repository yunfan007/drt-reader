using System.IO;
using System.Windows;
using Prt.App.Models;
using Prt.App.Services;
using Prt.Core;
using Prt.Core.Storage;
using Microsoft.Win32;
using StructLayoutKind = System.Runtime.InteropServices.LayoutKind;

namespace Prt.App.Views;

// 菜单命令（MainWindow 的 partial；D-06）
// 拆分依据：《工程改进方案》§4.8 / CRS 9.6.4 D-06；拆分**只做位置迁移**，未改行为。
public partial class MainWindow : Window
{
    // ─────────────────────────────── 菜单命令 ───────────────────────────────

    private void OnNewClick(object sender, RoutedEventArgs e) => NewDocument();

    private void OnOpenClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(OpenFilesAsync), () => OpenFilesAsync());

    private void OnImportHtmlClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ImportHtmlAsync), () => ImportHtmlAsync());

    /// <summary>
    /// 总设置页：改动**即时生效**（预览），点「确定」写入 settings.json 持久化；
    /// 取消或直接关闭窗口则回滚到打开设置页之前的状态。
    /// <para>
    /// 回滚口径：设置页自己持有草稿与初始快照，回滚时把快照交回来重放一遍
    /// （见 <see cref="ApplySettingsToUi"/>）——单一应用路径，界面不会漂移。
    /// </para>
    /// </summary>
    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow { Owner = this };
        var baseline = CaptureSettingsFromUi();
        dialog.LoadFrom(SettingsStore.Current);

        // 实时预览：设置页每动一项就把整份草稿交回来应用（不落盘）。
        dialog.SettingsChanged += (_, draft) =>
        {
            ApplySettingsToUi(draft, announce: false);
            SetStatus(Localizer.T("status.settings.preview"));
        };

        var confirmed = dialog.ShowDialog() == true;

        if (!confirmed)
        {
            // 取消 / 直接关闭：把打开之前的快照重放回界面，并明确告知已放弃。
            ApplySettingsToUi(baseline, announce: false);
            SetStatus(Localizer.T("status.settings.reverted"));
            return;
        }

        // 启动图属于文件操作，只在确认后落地（取消时不会有任何文件被复制）。
        var saveError = string.Empty;
        if (dialog.ResetSplashRequested)
        {
            SettingsStore.ResetSplashImage(out saveError);
        }
        else if (dialog.PendingSplashSource is { Length: > 0 } source)
        {
            if (SettingsStore.TrySetSplashImage(source, out var error))
            {
                SetStatus(Localizer.T("status.splash.updated"));
            }
            else
            {
                MessageBox.Show(this, Localizer.T("settings.splash.failed", error), Localizer.T("app.name"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // 启动图的实际落点由 SettingsStore 决定（改名 / 清理旧文件都在那里做），
        // 回填进草稿后再整体落盘，避免「先写图、后被草稿覆盖」。
        dialog.Draft.SplashImage = SettingsStore.Current.SplashImage;

        // 语言只在「确定」后落盘；界面文字要重启才完全生效，这里明确提示。
        var languageChanged = !string.Equals(dialog.Draft.Language, baseline.Language, StringComparison.Ordinal);
        Localizer.Apply(dialog.Draft.Language);

        SettingsStore.Update(dialog.Draft);
        if (!SettingsStore.TrySave(out var settingsError))
        {
            saveError = settingsError;
        }

        ApplySettingsToUi(dialog.Draft, announce: false);

        if (saveError.Length > 0)
        {
            // 设置只落程序目录（《设计取舍》第 13 条），没有「换个地方写」的退路，
            // 所以写不进去必须当场说清楚——否则用户会以为设置已生效，重启后全丢。
            var message = Localizer.T("settings.save.failed", saveError);
            SetStatus(message);
            MessageBox.Show(this, message, Localizer.T("app.name"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetStatus(languageChanged
            ? Localizer.T("status.language.restart")
            : Localizer.T("status.settings.applied"));
    }

    /// <summary>互动教程窗口（单实例：已打开则前置，不重复开）。</summary>
    private TutorialWindow? _tutorialWindow;

    /// <summary>
    /// 打开内置**互动教程**窗口（F1）：左边选课、右边读说明与效果，示例可一键插入当前文档。
    /// 用非模态窗口——读教程时可以直接在后面的编辑器里试，不用来回开关。
    /// </summary>
    private void OnOpenTutorialClick(object sender, RoutedEventArgs e)
    {
        if (_tutorialWindow is { IsLoaded: true })
        {
            _tutorialWindow.Activate();
            return;
        }

        _tutorialWindow = new TutorialWindow(InsertTutorialSnippet, ReadActiveDocumentText) { Owner = this };
        _tutorialWindow.Closed += (_, _) => _tutorialWindow = null;
        _tutorialWindow.Show();
        SetStatus(Localizer.T("status.tutorial.opened"));
    }

    /// <summary>把教程示例插入当前文档的光标处；没有可插入的文档时返回 false。</summary>
    private bool InsertTutorialSnippet(string snippet)
    {
        var view = ActiveView;
        if (view is null)
        {
            return false;
        }

        view.InsertAtCaret(snippet);
        return true;
    }

    /// <summary>读取当前文档全文（教程练习「校验我的写法」用）；没有打开的文档时返回 null。</summary>
    internal string? ReadActiveDocumentText() => ActiveView?.Text;

    /// <summary>打开内置《PRT 作者指南》（按任务查的参考手册，仍是文档）。</summary>
    private void OnOpenAuthorGuideClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(OpenBundledDocumentAsync), () => OpenBundledDocumentAsync(
            SampleDocument.LocateAuthorGuide(),
            Localizer.T("doc.authorguide"),
            Localizer.T("doc.authorguide.missing")));

    /// <summary>
    /// 打开随程序分发的说明文档（作者指南等）：已在标签中打开则直接激活，否则新开标签。
    /// 找不到文件时给出状态栏提示，不弹错误框。
    /// </summary>
    private async Task OpenBundledDocumentAsync(string? path, string label, string missingMessage)
    {
        if (path is null)
        {
            SetStatus(Localizer.T("status.bundled.missing", missingMessage));
            return;
        }

        await OpenPathAsync(path); // 内部已处理「已打开则激活对应标签」。
        SetStatus(Localizer.T("status.bundled.opened", label, Path.GetFileName(path)));
    }

    private void OnOpenSampleClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(OpenSampleAsync), () => OpenSampleAsync());

    /// <summary>打开随程序分发的示例文档；找不到时退回内置示例内容。</summary>
    private async Task OpenSampleAsync()
    {
        var path = SampleDocument.LocateFeatureTour();
        if (path is null)
        {
            SetStatus("未找到随程序分发的示例文档，已改用内置示例内容");
            if (!EnsureTabSlot())
            {
                return;
            }

            _untitledCounter++;
            AddTab(new DocumentTab { Text = SampleDocument.Welcome, UntitledIndex = _untitledCounter });
            return;
        }

        await OpenPathAsync(path);
    }

    private void OnActivationClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ActivationWindow { Owner = this };
        dialog.ShowDialog();
        SetStatus("授权：" + Activation.CurrentSummary());
    }

    private void OnSafetyCenterClick(object sender, RoutedEventArgs e)
        => Services.SafetyBridge.OpenCenter(Perisc.Safety.SafetyUiPage.Audit);

    private void OnSaveClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(SaveActiveAsync), () => SaveActiveAsync(forceDialog: false));

    private void OnSaveAsClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(SaveActiveAsync), () => SaveActiveAsync(forceDialog: true));

    private void OnReloadClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ReloadActiveAsync), () => ReloadActiveAsync());

    private void OnCloseTabClick(object sender, RoutedEventArgs e) => CloseActiveTab();

    private void OnCloseAllClick(object sender, RoutedEventArgs e)
    {
        foreach (var entry in _entries.ToList())
        {
            if (!ConfirmDiscard(entry))
            {
                break;
            }
            PushClosedTab(entry.Model);
            Tabs.Items.Remove(entry.Item);
            _entries.Remove(entry);
        }

        if (_entries.Count == 0)
        {
            // 全部关闭后落空：开完全空白的标签，不填「# 未命名文档」之类的示例内容。
            NewDocument(withWelcome: false);
        }
        else
        {
            UpdateOutline();
            UpdateProblems();
            UpdateStatusBar();
            UpdateWindowTitle();
        }
    }

    private void OnExportHtmlClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ExportAsAsync), () => ExportAsAsync("html"));

    private void OnExportMarkdownClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ExportAsAsync), () => ExportAsAsync("md"));

    private void OnExportPlainTextClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(ExportAsAsync), () => ExportAsAsync("text"));

    /// <summary>
    /// 导出内嵌附件（8.6）：逐个写到用户选择的目录；不改动源文档，也不解压 / 执行任何载荷。
    /// </summary>
    private void OnExportAttachmentsClick(object sender, RoutedEventArgs e)
    {
        var entry = ActiveEntry;
        if (entry is null || entry.Model.Attachments.Count == 0)
        {
            SetStatus("当前文档没有内嵌附件。");
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "选择附件导出目录",
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var attachment in entry.Model.Attachments)
            {
                var name = Path.GetFileName(attachment.Name);
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "attachment";
                }

                var target = Path.Combine(dialog.FolderName, name);
                var stem = Path.GetFileNameWithoutExtension(name);
                var extension = Path.GetExtension(name);
                for (var index = 2; !used.Add(target) || File.Exists(target); index++)
                {
                    target = Path.Combine(dialog.FolderName, stem + "-" + index + extension);
                }

                FileService.WriteBytes(target, attachment.Data);
            }

            SetStatus($"已导出 {entry.Model.Attachments.Count} 个附件到：{dialog.FolderName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出附件失败：\n" + ex.Message, "DRT 阅读器", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// 把一个或多个本地文件嵌入当前文档的附件区（8.6）。只更新内存中的附件区并标脏，
    /// 用户按保存后才落盘；已有附件逐字节保留，不自动解压、执行或加载任何载荷。
    /// </summary>
    private void OnAddAttachmentsClick(object sender, RoutedEventArgs e)
    {
        var entry = ActiveEntry;
        if (entry is null)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "选择要嵌入文档的附件",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var additions = new List<AttachmentFile>();
            foreach (var path in dialog.FileNames)
            {
                var name = Path.GetFileName(path);
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "attachment";
                }

                additions.Add(new AttachmentFile(name, FileService.ReadBytes(path, "读取要嵌入的附件")));
            }

            var region = AttachmentStore.Append(entry.Model.AttachmentRegion, additions);
            if (!AttachmentStore.TryParse(region, out var parsed, out var error))
            {
                throw new InvalidDataException("附件区校验失败：" + error);
            }

            entry.Model.AttachmentRegion = region;
            entry.Model.Attachments = parsed.ToArray();
            entry.View.MarkDirty();
            SetStatus($"已嵌入 {additions.Count} 个附件（共 {entry.Model.Attachments.Count} 个），保存后写入文件。");
            UpdateStatusBar();
            UpdateWindowTitle();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "嵌入附件失败：\n" + ex.Message, "DRT 阅读器", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnPrintClick(object sender, RoutedEventArgs e) =>
        RunGuarded(nameof(OnPrintClick), async () =>
        {
            // PSS 申报：使用打印机（DEV-07）。
            if (!await Services.SafetyBridge.EnsureAllowedAsync("DEV-07", "系统打印机", "打印当前文档", "打印"))
            {
                return;
            }
            PrintActiveDocument();
        });

    /// <summary>
    /// 打印当前文档：先打开分页预览（可选纸张 / 方向 / 边距、切黑白、调页眉页脚），
    /// 确认后交给系统打印对话框。打印用独立构建的文档，不影响屏幕预览。
    /// </summary>
    private void PrintActiveDocument()
    {
        var entry = ActiveEntry;
        if (entry is null)
        {
            SetStatus(Localizer.T("print.missing"));
            return;
        }

        var dialog = new PrintPreviewWindow(entry.Model.DisplayTitle, entry.View.BuildPrintableDocument)
        {
            Owner = this,
        };

        dialog.ShowDialog();
        SetStatus(dialog.Printed ? Localizer.T("status.print.done") : Localizer.T("status.print.cancelled"));
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnUndoClick(object sender, RoutedEventArgs e) => ActiveView?.Undo();

    private void OnRedoClick(object sender, RoutedEventArgs e) => ActiveView?.Redo();

    private void OnCutClick(object sender, RoutedEventArgs e) => ActiveView?.Cut();

    // 剪贴板的申报与写入收口在 DocumentView（经 SRT，DEV-05），此处只做转发——
    // 免得"命令层申报一次、视图层又申报一次"，单次许可下会连弹两次对话框。
    private void OnCopyClick(object sender, RoutedEventArgs e) => ActiveView?.Copy();

    private void OnPasteClick(object sender, RoutedEventArgs e) => ActiveView?.Paste();

    private void OnSelectAllClick(object sender, RoutedEventArgs e) => ActiveView?.SelectAllText();

    private void OnFindClick(object sender, RoutedEventArgs e) => ActiveView?.ShowFind(replace: false);

    private void OnReplaceClick(object sender, RoutedEventArgs e) => ActiveView?.ShowFind(replace: true);

    private void OnSelectLineClick(object sender, RoutedEventArgs e) => ActiveView?.SelectCurrentLine();

    private void OnComplianceClick(object sender, RoutedEventArgs e)
        => MessageBox.Show(this, PrtCapabilities.ComplianceStatement, "PRT 符合性声明", MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>
    /// 「帮助 → 快捷键…」显示的对照表文本（P7：抽成字段，好让自检盯着它别掉队）。
    /// <para>新增 / 改语义的快捷键必须同时更新这里与《使用指南》2.8 的对照表。</para>
    /// </summary>
    internal static string ShortcutHelpText =>
            "文件\n" +
            "  Ctrl+N        新建文档\n" +
            "  Ctrl+O        打开文档\n" +
            "  Ctrl+S        保存\n" +
            "  Ctrl+Shift+S  另存为\n" +
            "  Ctrl+W        关闭当前标签\n" +
            "  Ctrl+Shift+T  重新打开刚关闭的标签（最多记住 12 个）\n" +
            "  Ctrl+Tab      下一个标签（Ctrl+Shift+Tab 上一个；Ctrl+PageDown / Ctrl+PageUp 同）\n" +
            "  Ctrl+P        打印\n" +
            "\n查找与替换\n" +
            "  Ctrl+F        查找（命中全部高亮 + 「第 N / M 处」计数）\n" +
            "  Ctrl+H        替换\n" +
            "  F3 / Shift+F3 查找下一个 / 上一个（到底回绕）\n" +
            "\n编辑（同一按键，两处语义）\n" +
            "  Ctrl+Z / Ctrl+Y   撤销 / 重做（焦点在文本框里时归该控件自己的撤销栈）\n" +
            "  Ctrl+A        源码栏＝全选文本；可视化模式＝全选块\n" +
            "  Ctrl+C / X / V    源码栏＝文本剪贴板；可视化模式＝块级剪贴板\n" +
            "  Ctrl+L        源码栏＝选中整行；可视化模式＝选中落点块\n" +
            "  Alt+↑ / Alt+↓     源码栏＝整行上移 / 下移；可视化模式＝整块上移 / 下移\n" +
            "  Tab / Shift+Tab   提高 / 降低块层级（整块缩进）\n" +
            "  Delete        可视化模式＝删除选中块（连同子树）\n" +
            "  Esc           取消就地编辑 / 取消块选中（源码不变）\n" +
            "  Shift+Enter   在块内从光标所在行拆段；块首 Backspace＝并入上一块\n" +
            "  Ctrl+Enter    就地编辑 / 源码小窗：提交\n" +
            "\n编辑器与视图\n" +
            "  Ctrl+加号 / Ctrl+减号 / Ctrl+0   放大 / 缩小 / 重置缩放\n" +
            "  F1            打开内置教程\n" +
            "\n提示：上表「可视化模式」一列的按键只在焦点确在文档视图内时接管（源码栏 / 预览 / 就地编辑面）。";

    private void OnShortcutsClick(object sender, RoutedEventArgs e)
        => MessageBox.Show(this, ShortcutHelpText, "快捷键", MessageBoxButton.OK, MessageBoxImage.Information);

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        // 三个子动作复用「帮助」菜单的既有实现：文案只有一处来源，不在此重复维护。
        new AboutWindow
        {
            Owner = this,
            ShowActivationRequested = () => OnActivationClick(this, new RoutedEventArgs()),
            ShowComplianceRequested = () => OnComplianceClick(this, new RoutedEventArgs()),
            ShowShortcutsRequested = () => OnShortcutsClick(this, new RoutedEventArgs()),
        }.ShowDialog();
    }
}
