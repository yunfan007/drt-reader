using System.IO;
using System.Text;
using Perisc.Safety;
using Prt.Core.Storage;

namespace Prt.App.Services;

/// <summary>
/// 文档读写服务：统一的编码约定与磁盘访问入口。
/// <para>
/// 编码约定：PRT 源文件一律以 UTF-8 处理；读取时接受 UTF-8 BOM 并自动剥离，
/// 写入时不写 BOM（与主流 Markdown 工具保持一致，避免污染 diff）。
/// </para>
/// </summary>
internal static class FileService
{
    /// <summary>用于新建文档的默认文件名。</summary>
    public const string DefaultExtension = ".prt";

    /// <summary>文件对话框过滤器：只保留 PRT 与 Markdown 两种可打开格式。</summary>
    public const string Filter =
        "PRT 文档 (*.prt)|*.prt|Markdown 文档 (*.md)|*.md";

    /// <summary>
    /// 读取文本文件（按 UTF-8 解码，去除 BOM）。
    /// <para>
    /// 改走模块四 SRT（<see cref="SafeRuntime.File"/>）：调用 SRT 的函数即完成
    /// 「申报 → 裁决 → 执行 → 审计」四步（3.8），不存在"忘了申报"这一档；
    /// SRT 返回未执行（deny / 超时 / 模块不可用）时，本层**不执行**并向上抛出，
    /// 与 3.8 ③ 的「同失败语义」一致——不部分执行、不静默成功。
    /// </para>
    /// <para>
    /// 标准规定的文件级校验：
    /// · 字节不是合法 UTF-8 → 抛出 <c>E_ENCODING</c>（致命，不猜编码）；
    /// · 第一行不是 `<DocType=DRT>`（上一代 `<DocType=PRT>` 兼容接受）→ 抛出 <c>E_DOCHEAD</c>（致命，拒绝打开）。
    /// BOM 不算首行内容，也不参与行列计数。
    /// </para>
    /// </summary>
    public static string ReadAllText(string path) => ReadDocument(path).Text;

    /// <summary>
    /// 读取待导入的 HTML 源文件（不对正文做 E_DOCHEAD / 附件区校验）。
    /// 经 SRT <c>SafeRuntime.File.ReadText</c> 以 PRIV-01 申报；未获许可时不读取并抛出。
    /// </summary>
    public static string ReadImportText(string path)
    {
        var result = SafeRuntime.File.ReadText(path, "读取 HTML 文档");
        if (!result.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可本次读取（" + result.Code + "）：" + result.Detail);
        }

        return (result.Value ?? string.Empty).TrimStart('\uFEFF');
    }

    /// <summary>
    /// 读取文档正文与附件区（8.6）。附件区不参与正文解析，字节原样保留，保存时接回文末。
    /// </summary>
    public static DocumentFileContent ReadDocument(string path)
    {
        var result = SafeRuntime.File.ReadBytes(path, "读取 PRT 文档");
        if (!result.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可本次读取（" + result.Code + "）：" + result.Detail);
        }

        var bytes = result.Value ?? Array.Empty<byte>();
        var regionStart = AttachmentStore.FindRegionStart(bytes);
        var body = regionStart >= 0 ? bytes[..regionStart] : bytes;
        var region = regionStart >= 0 ? bytes[regionStart..] : null;

        // 剥离 BOM（若有）。
        var utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (body.Length >= 3 && body[0] == 0xEF && body[1] == 0xBB && body[2] == 0xBF)
        {
            body = body[3..];
        }

        // E_ENCODING：正文不是合法 UTF-8 时致命，不得猜编码；附件载荷不参与编码判断。
        if (!IsValidUtf8(body))
        {
            throw new InvalidDataException(
                "文件编码不是有效的 UTF-8（E_ENCODING）：" + path);
        }

        var text = utf8WithBom.GetString(body);

        // E_DOCHEAD：第一行必须逐字节是 <DocType=DRT>（5.2：行内不得出现其他字符）。
        // 只剥掉 Windows 换行带来的 CR，**不** Trim——首尾空白本身就是「其他字符」，
        // 用 Trim 放行会把 5.2 表里明确列举的一类错误悄悄变成合法。
        var firstLineEnd = text.AsSpan().IndexOf('\n');
        var firstLine = firstLineEnd < 0 ? text : text[..firstLineEnd];
        if (firstLine.EndsWith('\r'))
        {
            firstLine = firstLine[..^1];
        }

        // 上一代声明 <DocType=PRT> 作为等价声明接受（旧文档照常打开，解析层会提示升级写法）。
        if (!string.Equals(firstLine, "<DocType=DRT>", StringComparison.Ordinal)
            && !string.Equals(firstLine, "<DocType=PRT>", StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "文档第一行必须是 <DocType=DRT>（E_DOCHEAD）：" + path);
        }

        var attachments = Array.Empty<AttachmentFile>();
        if (region is not null)
        {
            if (!AttachmentStore.TryParse(region, out var parsed, out var error))
            {
                throw new InvalidDataException("附件区格式错误（E_LEX）：" + error);
            }

            attachments = parsed.ToArray();
        }

        return new DocumentFileContent
        {
            Text = text,
            AttachmentRegion = region,
            Attachments = attachments,
        };
    }

    /// <summary>判断字节序列是否为合法的 UTF-8 编码。</summary>
    private static bool IsValidUtf8(byte[] bytes)
    {
        var i = 0;
        while (i < bytes.Length)
        {
            var lead = bytes[i];

            // 1 字节：0xxxxxxx
            if (lead <= 0x7F)
            {
                i++;
                continue;
            }

            // 2 字节：110xxxxx 10xxxxxx
            if (lead >= 0xC2 && lead <= 0xDF)
            {
                if (i + 1 >= bytes.Length || (bytes[i + 1] & 0xC0) != 0x80)
                {
                    return false;
                }
                i += 2;
                continue;
            }

            // 3 字节：1110xxxx 10xxxxxx 10xxxxxx
            if (lead >= 0xE0 && lead <= 0xEF)
            {
                if (i + 2 >= bytes.Length
                    || (bytes[i + 1] & 0xC0) != 0x80
                    || (bytes[i + 2] & 0xC0) != 0x80)
                {
                    return false;
                }
                // 剔除非码位：U+D800–U+DFFF、U+FFFE、U+FFFF
                var cp = ((lead & 0x0F) << 12) | ((bytes[i + 1] & 0x3F) << 6) | (bytes[i + 2] & 0x3F);
                if (cp >= 0xD800 && cp <= 0xDFFF || cp == 0xFFFE || cp == 0xFFFF)
                {
                    return false;
                }
                i += 3;
                continue;
            }

            // 4 字节：11110xxx 10xxxxxx 10xxxxxx 10xxxxxx（最大 U+10FFFF）
            if (lead >= 0xF0 && lead <= 0xF4)
            {
                if (i + 3 >= bytes.Length
                    || (bytes[i + 1] & 0xC0) != 0x80
                    || (bytes[i + 2] & 0xC0) != 0x80
                    || (bytes[i + 3] & 0xC0) != 0x80)
                {
                    return false;
                }
                var cp = ((lead & 0x07) << 18) | ((bytes[i + 1] & 0x3F) << 12)
                    | ((bytes[i + 2] & 0x3F) << 6) | (bytes[i + 3] & 0x3F);
                if (cp > 0x10FFFF)
                {
                    return false;
                }
                i += 4;
                continue;
            }

            // 5/6 字节（已废弃）或无效起始字节
            return false;
        }
        return true;
    }

    /// <summary>
    /// 写入文本文件（UTF-8 无 BOM）。同样经 SRT：先建目录，再写文件，两步各自申报。
    /// <para>
    /// 不再先探一次 <c>Directory.Exists</c>：那是一次未申报的文件系统访问（3.8），
    /// 而 <c>Directory.CreateDirectory</c> 对已存在的目录本来就是空操作——
    /// 直接申报「创建目录」（对象按前缀匹配，同目录的后续写入复用同一份许可）即可。
    /// </para>
    /// </summary>
    public static void WriteAllText(string path, string text) => WriteDocument(path, text, null);

    /// <summary>
    /// 写正文并在末尾原样接回附件区（8.6）。附件区不重新排版、不重算大小，
    /// 保证"另存 = 正文按编辑器 + 附件逐字节不变"。
    /// </summary>
    public static void WriteDocument(string path, string text, byte[]? attachmentRegion)
    {
        EnsureDirectory(path);
        var body = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
        byte[] bytes;
        if (attachmentRegion is { Length: > 0 })
        {
            bytes = new byte[body.Length + attachmentRegion.Length];
            Buffer.BlockCopy(body, 0, bytes, 0, body.Length);
            Buffer.BlockCopy(attachmentRegion, 0, bytes, body.Length, attachmentRegion.Length);
        }
        else
        {
            bytes = body;
        }

        var result = SafeRuntime.File.WriteBytes(path, bytes, "保存 PRT 文档");
        if (!result.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可本次写入（" + result.Code + "）：" + result.Detail);
        }
    }

    /// <summary>读取任意字节（嵌入附件用；同样经 SRT 申报）。</summary>
    public static byte[] ReadBytes(string path, string purpose)
    {
        var result = SafeRuntime.File.ReadBytes(path, purpose);
        if (!result.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可本次读取（" + result.Code + "）：" + result.Detail);
        }

        return result.Value ?? Array.Empty<byte>();
    }

    /// <summary>写任意字节（导出附件用；同样经 SRT 申报）。</summary>
    public static void WriteBytes(string path, byte[] bytes)
    {
        EnsureDirectory(path);
        var result = SafeRuntime.File.WriteBytes(path, bytes, "导出附件");
        if (!result.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可本次写入（" + result.Code + "）：" + result.Detail);
        }
    }

    private static void EnsureDirectory(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        var created = SafeRuntime.File.CreateDirectory(directory, "创建文档所在目录");
        if (!created.Executed)
        {
            throw new UnauthorizedAccessException(
                "安全模块未许可创建目录（" + created.Code + "）：" + created.Detail);
        }
    }

    /// <summary>取适合作为标签页标题的文件名。</summary>
    public static string DisplayName(string? path)
        => string.IsNullOrWhiteSpace(path) ? "未命名" : Path.GetFileName(path);

    /// <summary>取文件所在目录（用于解析图片等相对资源）。</summary>
    public static string? DirectoryOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        return Path.GetDirectoryName(Path.GetFullPath(path));
    }
}

