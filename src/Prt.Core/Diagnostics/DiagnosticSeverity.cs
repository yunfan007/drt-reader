namespace Prt.Core.Diagnostics;

/// <summary>诊断严重级别。对应《PRT 标准》14.4 节的「致命错误」与「警告」。</summary>
public enum DiagnosticSeverity
{
    /// <summary>提示信息，不影响输出。</summary>
    Info,

    /// <summary>宽松模式下的警告：该问题已按降级处理（标准 14.4）。</summary>
    Warning,

    /// <summary>致命错误：严格模式下应终止并报告位置（标准 14.4）。</summary>
    Error,
}
