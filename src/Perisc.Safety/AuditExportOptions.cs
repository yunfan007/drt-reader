using System;

namespace Perisc.Safety;

/// <summary>审计导出选项（4.7）：目前仅支持 JSON Lines（4.4）。</summary>
public sealed class AuditExportOptions
{
    public AuditExportOptions(string path, DateTimeOffset? from = null, DateTimeOffset? to = null, bool jsonLines = true)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        From = from;
        To = to;
        JsonLines = jsonLines;
    }

    public string Path { get; internal set; }
    public DateTimeOffset? From { get; internal set; }
    public DateTimeOffset? To { get; internal set; }

    /// <summary>目前仅支持 JSON Lines（4.4）。</summary>
    public bool JsonLines { get; internal set; }
}
