using System.IO;
using Microsoft.Win32;
using Prt.App.Models;
using Prt.App.Services;

namespace Prt.App.Views;

// 保存对话框与「未命名标签先问路径再保存」的共用入口（MainWindow 的 partial）。
public partial class MainWindow
{
    /// <summary>保存对话框的默认文件名：已落盘用原文件名，未命名用标签标题 + 默认扩展名。</summary>
    internal static string DefaultSaveFileName(DocumentTab model) => string.IsNullOrEmpty(model.FilePath)
        ? model.Title + FileService.DefaultExtension
        : Path.GetFileName(model.FilePath);

    /// <summary>弹出保存对话框并返回所选路径；取消返回 null。保存 / 另存为 / 全部保存 / 关闭前保存共用。</summary>
    private string? PromptSavePath(TabEntry entry)
    {
        var path = entry.Model.FilePath;
        var dialog = new SaveFileDialog
        {
            Filter = FileService.Filter,
            DefaultExt = FileService.DefaultExtension,
            Title = "保存 PRT 文档",
            FileName = DefaultSaveFileName(entry.Model),
            InitialDirectory = FileService.DirectoryOf(path),
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>关闭未保存标签前选择「是=保存」时走的分支：未命名先询问保存路径，再同步保存。</summary>
    private bool TrySaveEntryInteractive(TabEntry entry)
    {
        var path = entry.Model.FilePath;
        if (string.IsNullOrEmpty(path))
        {
            path = PromptSavePath(entry);
            if (path is null)
            {
                return false;
            }
        }

        return SaveEntrySync(entry, path);
    }
}