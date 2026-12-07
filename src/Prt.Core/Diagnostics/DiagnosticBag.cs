namespace Prt.Core.Diagnostics;

/// <summary>
/// 诊断集合。负责收集解析过程中的全部诊断，并在需要时按标准 14.4 节排序与去重：
/// 警告按源位置（行号，再列号）升序排列；同一源位置同一类问题合并为一次。
/// </summary>
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _items = new();

    public IReadOnlyList<Diagnostic> Items => _items;

    public bool HasErrors
    {
        get
        {
            foreach (var item in _items)
            {
                if (item.Severity == DiagnosticSeverity.Error)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public int ErrorCount
    {
        get
        {
            var count = 0;
            foreach (var item in _items)
            {
                if (item.Severity == DiagnosticSeverity.Error)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public int WarningCount
    {
        get
        {
            var count = 0;
            foreach (var item in _items)
            {
                if (item.Severity == DiagnosticSeverity.Warning)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public void Add(DiagnosticSeverity severity, string code, string message, int line, int column)
        => _items.Add(new Diagnostic(severity, code, message, line, column));

    public void Info(string code, string message, int line, int column)
        => Add(DiagnosticSeverity.Info, code, message, line, column);

    public void Warn(string code, string message, int line, int column)
        => Add(DiagnosticSeverity.Warning, code, message, line, column);

    public void Error(string code, string message, int line, int column)
        => Add(DiagnosticSeverity.Error, code, message, line, column);

    /// <summary>
    /// 按标准 14.4 返回排序并去重后的诊断列表：先按行号、再按列号升序；
    /// 同一「行:列 + 代码 + 内容」只保留一次。
    /// </summary>
    public IReadOnlyList<Diagnostic> SortedAndDeduplicated()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Diagnostic>();

        foreach (var item in _items.OrderBy(d => d.Line).ThenBy(d => d.Column))
        {
            var key = $"{item.Line}:{item.Column}|{item.Code}|{item.Message}";
            if (seen.Add(key))
            {
                result.Add(item);
            }
        }
        return result;
    }

    public IEnumerator<Diagnostic> GetEnumerator() => _items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
