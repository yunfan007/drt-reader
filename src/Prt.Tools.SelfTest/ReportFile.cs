using System.Text;

namespace Prt.Tools.SelfTest;

/// <summary>
/// 自检报告的**只读解析**：把 Prt.App 写出的文本拆成用例行 + 结果行。
/// 只认两个前缀（`[通过] ` / `[失败] `）与结果行——报告格式是 Prt.App 的对外产物，
/// 这里不重写它，只读它。
/// </summary>
internal sealed class ReportFile
{
    private ReportFile(string path, List<CaseLine> cases, string summary)
    {
        Path = path;
        Cases = cases;
        Summary = summary;
    }

    /// <summary>报告文件路径。</summary>
    public string Path { get; }

    /// <summary>按报告顺序排列的用例。</summary>
    public List<CaseLine> Cases { get; }

    /// <summary>结果行（`结果：通过 N 项，失败 M 项。`）；没有则空串。</summary>
    public string Summary { get; }

    /// <summary>失败的用例数。</summary>
    public int FailedCount => Cases.Count(c => !c.Passed);

    /// <summary>读一份报告；文件不存在或读不动时返回 null（调用方据此说人话）。</summary>
    public static ReportFile? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return Parse(path, File.ReadAllLines(path, Encoding.UTF8));
        }
        catch (IOException)
        {
            // 报告正在被 Prt.App 逐行追加：读不到就当作"暂时没有"，下一轮再看。
            return null;
        }
    }

    /// <summary>只取用例行（实时进度用）：过滤掉头部、过滤说明与结果行。</summary>
    public static List<CaseLine> ParseCases(string path)
    {
        if (!File.Exists(path))
        {
            return new List<CaseLine>();
        }

        try
        {
            return ParseCases(File.ReadAllLines(path, Encoding.UTF8));
        }
        catch (IOException)
        {
            return new List<CaseLine>();
        }
    }

    private static ReportFile Parse(string path, string[] lines)
    {
        var summary = lines.FirstOrDefault(l => l.StartsWith("结果：", StringComparison.Ordinal)) ?? string.Empty;
        return new ReportFile(path, ParseCases(lines), summary);
    }

    private static List<CaseLine> ParseCases(string[] lines)
    {
        var cases = new List<CaseLine>();
        foreach (var line in lines)
        {
            var parsed = TryParseCase(line);
            if (parsed is { } item)
            {
                cases.Add(item);
            }
        }

        return cases;
    }

    /// <summary>把一行解析成用例；不是用例行时返回 null。</summary>
    public static CaseLine? TryParseCase(string line)
    {
        bool passed;
        if (line.StartsWith("[通过] ", StringComparison.Ordinal))
        {
            passed = true;
        }
        else if (line.StartsWith("[失败] ", StringComparison.Ordinal))
        {
            passed = false;
        }
        else
        {
            return null;
        }

        var body = line[5..];
        var split = body.IndexOf(" —— ", StringComparison.Ordinal);
        var name = split < 0 ? body : body[..split];
        var detail = split < 0 ? string.Empty : body[(split + 4)..];
        return new CaseLine(passed, name, detail);
    }
}
