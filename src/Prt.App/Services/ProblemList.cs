using System.Collections.Generic;
using System.Linq;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>
/// 诊断列表的**纯逻辑**：投影、过滤、计数、上下条定位。
/// <para>
/// 与 WPF 无关，因此可以在自检里逐条验证；面板只负责把结果绑上去。
/// </para>
/// </summary>
internal static class ProblemList
{
    /// <summary>把解析结果投影成面板行，按「行 → 列 → 严重度」稳定排序后再过滤。</summary>
    internal static IReadOnlyList<ProblemItem> Build(
        IEnumerable<Diagnostic>? diagnostics, string? fileLabel, ProblemFilter filter)
    {
        if (diagnostics is null)
        {
            return Array.Empty<ProblemItem>();
        }

        var ordered = diagnostics
            .OrderBy(diagnostic => diagnostic.Line)
            .ThenBy(diagnostic => diagnostic.Column)
            .ThenBy(diagnostic => diagnostic.Severity)
            .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .Where(diagnostic => filter == ProblemFilter.All || Matches(diagnostic.Severity, filter))
            .Select(diagnostic => new ProblemItem(diagnostic, fileLabel ?? "<内存>"))
            .ToList();

        return ordered;
    }

    /// <summary>三类计数（不受过滤影响，状态栏与面板标题始终显示全量）。</summary>
    internal static (int Errors, int Warnings, int Infos) Count(IEnumerable<Diagnostic>? diagnostics)
    {
        var errors = 0;
        var warnings = 0;
        var infos = 0;
        if (diagnostics is null)
        {
            return (0, 0, 0);
        }

        foreach (var diagnostic in diagnostics)
        {
            switch (diagnostic.Severity)
            {
                case DiagnosticSeverity.Error:
                    errors++;
                    break;
                case DiagnosticSeverity.Warning:
                    warnings++;
                    break;
                default:
                    infos++;
                    break;
            }
        }

        return (errors, warnings, infos);
    }

    /// <summary>
    /// 从 <paramref name="current"/> 出发找下一条（<paramref name="delta"/> 为 ±1），越界回绕。
    /// 空列表返回 -1；当前项不在列表里时从按方向的端点开始。
    /// </summary>
    internal static int NextIndex(IReadOnlyList<ProblemItem> items, int current, int delta)
    {
        if (items is null || items.Count == 0)
        {
            return -1;
        }

        if (current < 0 || current >= items.Count)
        {
            return delta >= 0 ? 0 : items.Count - 1;
        }

        var next = (current + (delta >= 0 ? 1 : -1) + items.Count) % items.Count;
        return next;
    }

    private static bool Matches(DiagnosticSeverity severity, ProblemFilter filter) => filter switch
    {
        ProblemFilter.Error => severity == DiagnosticSeverity.Error,
        ProblemFilter.Warning => severity == DiagnosticSeverity.Warning,
        ProblemFilter.Info => severity == DiagnosticSeverity.Info,
        _ => true,
    };
}
