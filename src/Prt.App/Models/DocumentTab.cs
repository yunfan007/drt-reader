using Prt.App.Services;
using Prt.Core.Storage;

namespace Prt.App.Models;

/// <summary>一个打开中的文本文档（标签页的纯数据部分，不含任何界面元素）。</summary>
public sealed class DocumentTab
{
    /// <summary>磁盘路径；新建未保存时为 null。</summary>
    public string? FilePath { get; set; }

    /// <summary>新建文档的序号（用于区分多个「未命名」标签）。</summary>
    public int UntitledIndex { get; set; }

    /// <summary>文档格式：PRT 或 Markdown。新建文档默认 PRT。</summary>
    public DocumentFileFormat FileFormat { get; set; } = DocumentFileFormat.Prt;

    /// <summary>标签页标题（以文件名为准，未命名时按序号区分）。</summary>
    public string Title => FilePath is null
        ? (UntitledIndex > 0 ? $"未命名-{UntitledIndex}" : "未命名")
        : FileService.DisplayName(FilePath);

    /// <summary>当前文本内容。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>附件区原始字节（含起始标记；没有附件时为 null）。保存时原样接回文末。</summary>
    public byte[]? AttachmentRegion { get; set; }

    /// <summary>解析出的附件表（只读；不参与正文渲染）。</summary>
    public IReadOnlyList<AttachmentFile> Attachments { get; set; } = Array.Empty<AttachmentFile>();

    /// <summary>自上次保存以来是否有修改。</summary>
    public bool IsDirty { get; set; }

    /// <summary>是否尚未落盘的新建文档。</summary>
    public bool IsUntitled => FilePath is null;

    /// <summary>完整标题（含脏标记），用于标签页与窗口标题。</summary>
    public string DisplayTitle => Title + (IsDirty ? " *" : string.Empty);
}
