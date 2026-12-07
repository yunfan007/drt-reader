using System.Text;

namespace Prt.Core.Storage;

/// <summary>
/// 附件存储区（标准 8.6）：正文之后的二进制附件。
/// <para>
/// 起点是 <c>\x1E DRT-ATTACH \x1E</c> + 行尾；之后每条记录为
/// <c>&lt;大小&gt; &lt;文件名&gt;&lt;行尾&gt;&lt;恰好 大小 字节&gt;</c>。
/// 这里只做**定位、校验、逐条读出**，不改动任何字节；保存时由调用方把原始区段原样接回正文末尾。
/// </para>
/// </summary>
public static class AttachmentStore
{
    /// <summary>记录分隔符（C0 控制字符，正文中非法）。</summary>
    public const byte RecordSeparator = 0x1E;

    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("\u001EDRT-ATTACH\u001E");
    private static readonly char[] ForbiddenNameChars = { '\r', '\n', '\u001e', '\0' };

    /// <summary>在整份文件字节里找附件区起点；没有则返回 -1。正文中不可能出现该序列（8.6）。</summary>
    public static int FindRegionStart(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < Marker.Length)
        {
            return -1;
        }

        for (var i = 0; i <= bytes.Length - Marker.Length; i++)
        {
            if (bytes[i] == RecordSeparator && bytes.Slice(i, Marker.Length).SequenceEqual(Marker))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// 解析附件区（必须以标记开头）。失败给出人可读原因，调用方据此报 <c>E_LEX</c>。
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> region, out List<AttachmentFile> attachments, out string error)
    {
        attachments = new List<AttachmentFile>();
        error = string.Empty;

        if (region.Length < Marker.Length || !region[..Marker.Length].SequenceEqual(Marker))
        {
            error = "附件区没有以 \\x1EDRT-ATTACH\\x1E 开头";
            return false;
        }

        var position = Marker.Length;
        if (position >= region.Length || (region[position] != (byte)'\r' && region[position] != (byte)'\n'))
        {
            error = "附件区标记之后缺少行尾";
            return false;
        }

        SkipLineEnding(region, ref position);

        var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        while (position < region.Length)
        {
            if (!TryReadHeaderLine(region, ref position, decoder, out var header, out error))
            {
                return false;
            }

            var space = header.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0 || space == header.Length - 1 || header.AsSpan(space + 1).IndexOf(' ') >= 0)
            {
                error = "附件头部必须是「大小 文件名」两个字段";
                return false;
            }

            var sizeText = header[..space];
            if (sizeText.Length == 0 || sizeText[0] == '0' && sizeText.Length > 1
                || !uint.TryParse(sizeText, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var size))
            {
                error = "附件大小不是无前导零的十进制整数：" + sizeText;
                return false;
            }

            var name = header[(space + 1)..];
            if (name.IndexOfAny(ForbiddenNameChars) >= 0)
            {
                error = "附件文件名含禁用字符";
                return false;
            }

            if (size > int.MaxValue || position + (int)size > region.Length)
            {
                error = "附件载荷被截断：" + name;
                return false;
            }

            var data = region.Slice(position, (int)size).ToArray();
            position += (int)size;
            attachments.Add(new AttachmentFile(name, data));
        }

        return true;
    }

    /// <summary>构造一条附件区字节（用于自检与将来「插入附件」；不改变已有记录的字节）。</summary>
    public static byte[] BuildRegion(IEnumerable<AttachmentFile> attachments)
    {
        var buffer = new List<byte>(Marker.Length + 64);
        buffer.AddRange(Marker);
        buffer.Add((byte)'\n');
        foreach (var attachment in attachments)
        {
            var header = attachment.Data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " " + attachment.Name + "\n";
            buffer.AddRange(Encoding.UTF8.GetBytes(header));
            buffer.AddRange(attachment.Data);
        }

        return buffer.ToArray();
    }

    /// <summary>读一条头部行：行尾接受 LF / CR / CRLF（8.6.1），头部按 UTF-8 严格解码。</summary>
    private static bool TryReadHeaderLine(
        ReadOnlySpan<byte> region,
        ref int position,
        Encoding decoder,
        out string header,
        out string error)
    {
        header = string.Empty;
        error = string.Empty;

        var start = position;
        var cursor = start;
        while (cursor < region.Length && region[cursor] != (byte)'\r' && region[cursor] != (byte)'\n')
        {
            cursor++;
        }

        if (cursor >= region.Length)
        {
            error = "附件头部行没有行尾";
            return false;
        }

        try
        {
            header = decoder.GetString(region.Slice(start, cursor - start));
        }
        catch (DecoderFallbackException)
        {
            error = "附件头部行不是合法 UTF-8";
            return false;
        }

        position = cursor;
        SkipLineEnding(region, ref position);
        return true;
    }

    private static void SkipLineEnding(ReadOnlySpan<byte> region, ref int position)
    {
        if (position < region.Length && region[position] == (byte)'\r')
        {
            position++;
        }

        if (position < region.Length && region[position] == (byte)'\n')
        {
            position++;
        }
    }
}
