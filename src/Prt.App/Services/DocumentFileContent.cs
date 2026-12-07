using Prt.Core.Storage;

namespace Prt.App.Services;

/// <summary>读盘结果：正文（已去 BOM）+ 附件区原始字节（没有附件时为 null）+ 解析出的附件表。</summary>
internal sealed class DocumentFileContent
{
    public required string Text { get; init; }

    public byte[]? AttachmentRegion { get; init; }

    public IReadOnlyList<AttachmentFile> Attachments { get; init; } = Array.Empty<AttachmentFile>();
}
