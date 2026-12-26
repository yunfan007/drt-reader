using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>
/// 诊断面板的一行（只读投影）。
/// <para>
/// 3.0 的 <c>DiagnosticRow</c> 只拼了「严重度 · 代码 · 行列」，既不符合标准 21.4.5 的单行写法，
/// 也没法直接复制给作者。这里把「给界面看的字段」与「给作者看的文本」分开：
/// 界面按字段分行排版，复制走 <see cref="StandardText"/>。
/// </para>
/// </summary>
internal sealed class ProblemItem
{
    internal ProblemItem(Diagnostic diagnostic, string? fileLabel, string? groupLabel = null, object? owner = null)
    {
        Diagnostic = diagnostic;
        FileLabel = string.IsNullOrWhiteSpace(fileLabel) ? "<内存>" : fileLabel;
        GroupLabel = string.IsNullOrWhiteSpace(groupLabel) ? FileLabel : groupLabel;
        Owner = owner;
    }

    public Diagnostic Diagnostic { get; }

    public string FileLabel { get; }

    /// <summary>面板分组标题：优先用文档显示名（未命名标签页区分彼此），标准单行文本仍用 <see cref="FileLabel"/>。</summary>
    public string GroupLabel { get; }

    /// <summary>所属标签页（由宿主传入，供跨标签跳转定位）；纯逻辑测试可为 <c>null</c>。</summary>
    public object? Owner { get; }

    public DiagnosticSeverity Severity => Diagnostic.Severity;

    /// <summary>「错误」「警告」「提示」——标准 21.4.5 只允许这三个词。</summary>
    public string SeverityText => Diagnostic.SeverityText;

    public string Code => Diagnostic.DisplayCode;

    public string Message => Diagnostic.Message;

    public int Line => Diagnostic.Line;

    public int Column => Diagnostic.Column;

    /// <summary>`行:列`，面板第二行左侧显示。</summary>
    public string Location => Diagnostic.Line + ":" + Diagnostic.Column;

    /// <summary>「严重度 代码 · 行列」单行摘要（面板第二行）。</summary>
    public string Meta => SeverityText + " " + Code + " · " + Location;

    /// <summary>左侧色条与级别文字的颜色（跟随界面明暗）。</summary>
    public System.Windows.Media.Brush SeverityBrush
        => Rendering.ColorUtil.Brush(SeverityColor(), System.Windows.Media.Colors.Gray);

    /// <summary>
    /// 标准 21.4.5 的单行写法：`&lt;文件&gt;:&lt;行&gt;:&lt;列&gt;: 严重度 代码: 消息`。
    /// 复制到剪贴板、写进报告、命令行输出都用这一份，避免三处各写一遍。
    /// </summary>
    public string StandardText => Diagnostic.ToStandardText(FileLabel);

    private string SeverityColor()
    {
        var dark = App.Palette.IsDark;
        return Diagnostic.Severity switch
        {
            DiagnosticSeverity.Error => dark ? "#ff99a4" : "#c42b1c",
            DiagnosticSeverity.Warning => dark ? "#fce100" : "#9d5d00",
            _ => dark ? "#60cdff" : "#0078d4",
        };
    }
}
