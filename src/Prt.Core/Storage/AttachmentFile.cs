namespace Prt.Core.Storage;

/// <summary>一个内嵌附件（8.6）：原始文件名 + 不透明载荷。</summary>
public sealed class AttachmentFile
{
    public AttachmentFile(string name, byte[] data)
    {
        Name = name;
        Data = data;
    }

    /// <summary>原始文件名（不含行尾、0x1E、0x00）。</summary>
    public string Name { get; }

    /// <summary>载荷字节（原样，不做编码假设）。</summary>
    public byte[] Data { get; }
}
