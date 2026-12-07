namespace Prt.Core.Diagnostics;

/// <summary>
/// 一条诊断信息。位置为源文本中的「行号:列号」，均从 1 起（标准 21.4）。
/// </summary>
public sealed class Diagnostic
{
    public Diagnostic(DiagnosticSeverity severity, string code, string message, int line, int column)
    {
        Severity = severity;
        Code = code;
        Message = message;
        Line = line;
        Column = column;
    }

    public DiagnosticSeverity Severity { get; }

    /// <summary>诊断代码，如 PRT0001；便于工具化处理与去重。</summary>
    public string Code { get; }

    /// <summary>
    /// 面向作者展示的代码（21.4.5：警告必须以 <c>W_</c> 开头）。
    /// <para>
    /// 内部仍保留稳定的 <see cref="Code"/> 供去重、测试与文档引用；
    /// 展示层把历史 <c>PRT00xx</c> 警告映射到标准形态，避免同一份报告里
    /// "有的警告是 W_TABLE、有的是 PRT0019" 这种自相矛盾的写法。
    /// </para>
    /// </summary>
    public string DisplayCode => Severity == DiagnosticSeverity.Warning && !Code.StartsWith("W_", StringComparison.Ordinal)
        ? Code switch
        {
            PrtDiagnosticCodes.ChineseFormatError => "W_FORMAT",
            PrtDiagnosticCodes.ComputationNotSupported => "W_DEGRADE",
            PrtDiagnosticCodes.Degradation => "W_DEGRADE",
            PrtDiagnosticCodes.InvalidMetaEntry => "W_META",
            PrtDiagnosticCodes.LegacyDocumentHeader => "W_LEGACY",
            _ => "W_" + Code,
        }
        : Code;

    /// <summary>人类可读的描述文本。</summary>
    public string Message { get; }

    /// <summary>行号（从 1 起）。</summary>
    public int Line { get; }

    /// <summary>列号（从 1 起）。</summary>
    public int Column { get; }

    /// <summary>严重度的中文写法（21.4.5：只能是「错误」「警告」「提示」三者之一）。</summary>
    public string SeverityText => Severity switch
    {
        DiagnosticSeverity.Error => "错误",
        DiagnosticSeverity.Warning => "警告",
        _ => "提示",
    };

    /// <summary>简短定位文本：`行号:列号 内容`（面板内联展示用）。</summary>
    public string Format() => $"{Line}:{Column} {Message}";

    /// <summary>
    /// 标准 21.4.5 的单条诊断样式，逐字节可预测：
    /// <c>&lt;文件&gt;:&lt;行&gt;:&lt;列&gt;: 严重度 代码: 消息</c>。
    /// <para>
    /// <paramref name="file"/> 传 <c>null</c> 表示内存文档，写成 <c>&lt;内存&gt;</c>。
    /// 这套写法只用于**面向作者的文本输出**（命令行、导出报告）；界面面板仍按字段分行展示。
    /// </para>
    /// </summary>
    public string ToStandardText(string? file = null)
        => $"{file ?? "<内存>"}:{Line}:{Column}: {SeverityText} {DisplayCode}: {Message}";

    public override string ToString() => $"{Severity} {Code} {Format()}";
}
