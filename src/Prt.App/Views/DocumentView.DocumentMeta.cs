using System.Text;
using System.Windows;
using System.Windows.Controls;
using Prt.App.Services;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P4（§4.7 第 1 行）：文首 `::: meta` 的读写。
//
// 口径：
//   · 只认**第 7 章第 1 节**的已知键（title / subtitle / author / date / lang / theme / strict）；
//     其余行（version / timezone / tags / toc / numeration / glossary / `custom.*` …）**原样保留**——
//     面板没展示的东西不该被面板吃掉。
//   · `meta` 必须写在文首（标准 9.1）：文档还没有 `meta` 时，在**最前面**补一块。
//   · 一次应用 = 一次选区替换 = 一步撤销。
public partial class DocumentView : UserControl
{
    /// <summary>面板展示并允许改动的键（顺序即写回顺序）。</summary>
    private static readonly string[] MetaEditableKeys =
        ["title", "subtitle", "author", "date", "lang", "theme", "strict"];

    /// <summary>读取当前文档属性（供「文档属性」窗口预填）。</summary>
    internal DocumentProperties ReadDocumentProperties()
    {
        var metadata = Document?.Metadata;
        return new DocumentProperties(
            metadata?.Title ?? string.Empty,
            metadata?.Subtitle ?? string.Empty,
            string.Join("，", metadata?.Authors ?? []),
            metadata?.Date ?? string.Empty,
            metadata?.Language ?? string.Empty,
            metadata?.Theme ?? string.Empty,
            metadata?.Strict is { } strict ? (strict ? "true" : "false") : string.Empty);
    }

    /// <summary>打开「文档属性」窗口；取消时源码不动。</summary>
    internal bool ShowDocumentProperties()
    {
        var window = new DocumentPropertiesWindow(ReadDocumentProperties(), Window.GetWindow(this));
        if (window.ShowDialog() != true || window.Values is not { } values)
        {
            return false;
        }

        if (!ApplyDocumentProperties(values, out var reason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.nowrite", reason));
            return false;
        }

        return true;
    }

    /// <summary>把文档属性写回文首 `::: meta`（没有就补一块）；一次应用 = 一步撤销。</summary>
    internal bool ApplyDocumentProperties(DocumentProperties values, out string reason)
    {
        ArgumentNullException.ThrowIfNull(values);
        reason = string.Empty;

        var newline = Newline;
        var desired = new List<(string Key, string Value)>();
        AddIfAny(desired, "title", values.Title);
        AddIfAny(desired, "subtitle", values.Subtitle);
        foreach (var author in SplitAuthors(values.Authors))
        {
            desired.Add(("author", author));
        }

        AddIfAny(desired, "date", values.Date);
        AddIfAny(desired, "lang", values.Language);
        AddIfAny(desired, "theme", values.Theme);
        AddIfAny(desired, "strict", values.StrictText);

        var text = Editor.Text;
        if (TryGetMetaBlockSpan(out var blockStart, out var blockEnd, out var bodyStart, out var bodyEnd))
        {
            var kept = new List<string>();
            foreach (var line in text[bodyStart..bodyEnd].Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
                var key = colon > 0 ? trimmed[..colon].Trim().ToLowerInvariant() : string.Empty;
                if (!MetaEditableKeys.Contains(key, StringComparer.Ordinal))
                {
                    kept.Add(trimmed);   // 面板不管的键：原样留着
                }
            }

            var body = string.Join(newline, desired.Select(pair => pair.Key + ": " + pair.Value).Concat(kept));
            var rebuilt = body.Length == 0
                ? "::: meta" + newline + "::: end meta"
                : "::: meta" + newline + body + newline + "::: end meta";

            var updated = string.Concat(text.AsSpan(0, blockStart), rebuilt, text.AsSpan(blockEnd));
            return ApplyBatchText(updated, Localizer.T("status.meta.written"));
        }

        // 还没有 meta：在文首补一块（标准 9.1 要求写在文首）。
        var head = new StringBuilder();
        head.Append("::: meta").Append(newline);
        foreach (var (key, value) in desired)
        {
            head.Append(key).Append(": ").Append(value).Append(newline);
        }

        head.Append("::: end meta").Append(newline).Append(newline);
        return ApplyBatchText(head + text, Localizer.T("status.meta.added"));
    }

    private static void AddIfAny(List<(string Key, string Value)> target, string key, string value)
    {
        if (value.Length > 0)
        {
            target.Add((key, value));
        }
    }

    /// <summary>作者框里允许中文逗号 / 英文逗号 / 分号分隔。</summary>
    private static IEnumerable<string> SplitAuthors(string text)
        => text.Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// 定位文首 `meta` 块：<c>[块首行行首, 结束围栏行尾)</c> 与正文区间。
    /// 用解析器给出的 <see cref="MetaBlock"/>（行号由解析器回填），不靠字符串猜。
    /// </summary>
    private bool TryGetMetaBlockSpan(out int blockStart, out int blockEnd, out int bodyStart, out int bodyEnd)
    {
        blockStart = 0;
        blockEnd = 0;
        bodyStart = 0;
        bodyEnd = 0;

        if (Document is not { } document)
        {
            return false;
        }

        var meta = document.Root.Children.OfType<MetaBlock>().FirstOrDefault();
        if (meta is null || meta.Line <= 0)
        {
            return false;
        }

        var text = Editor.Text;
        var (openerStart, openerLength) = GetLineSpan(text, meta.Line);
        if (openerStart < 0)
        {
            return false;
        }

        var closerLine = Math.Max(meta.Line, meta.EndLine);
        var (closerStart, closerLength) = GetLineSpan(text, closerLine);
        if (closerStart < 0 || closerLine == meta.Line)
        {
            // 单行 `::: meta … :::` 或解析器没给出结束行：退化为只替换首行之后到块末。
            closerStart = openerStart + openerLength;
            closerLength = 0;
        }

        blockStart = openerStart;
        blockEnd = closerStart + closerLength;
        bodyStart = Math.Min(openerStart + openerLength, blockEnd);
        bodyEnd = Math.Max(bodyStart, closerStart);
        return true;
    }

    /// <summary>自检用：等价于在窗口里填好值并点「应用」。</summary>
    internal bool ApplyDocumentPropertiesForTest(DocumentProperties values, out string reason)
        => ApplyDocumentProperties(values, out reason);
}
