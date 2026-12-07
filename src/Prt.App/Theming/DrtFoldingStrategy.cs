using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;

namespace Prt.App.Theming;

/// <summary>
/// 源码栏折叠策略：把 DRT 的容器围栏、代码围栏与章节段落折起来。
/// <para>
/// 只认三种可静态判定的结构，不做猜测：
/// </para>
/// <list type="bullet">
///   <item><c>::: 类型</c> … <c>:::</c> 容器（同名围栏成对，允许嵌套）；</item>
///   <item><c>```</c> … <c>```</c> 代码块；</item>
///   <item><c>#</c> 标题：折叠到下一个同级或更高级标题之前。</item>
/// </list>
/// </summary>
internal static class DrtFoldingStrategy
{
    /// <summary>重算全部折叠区间并交给管理器。</summary>
    internal static void UpdateFoldings(FoldingManager manager, TextDocument document)
    {
        var foldings = new List<NewFolding>();
        var containers = new Stack<(int Start, int Line)>();
        var headings = new Stack<(int Level, int Start, int Line)>();
        var codeStart = -1;

        for (var lineNumber = 1; lineNumber <= document.LineCount; lineNumber++)
        {
            var line = document.GetLineByNumber(lineNumber);
            var text = document.GetText(line).TrimEnd();

            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                if (codeStart < 0)
                {
                    codeStart = line.Offset;
                }
                else
                {
                    AddIfMultiline(foldings, codeStart, line.EndOffset, "代码块");
                    codeStart = -1;
                }

                continue;
            }

            if (text.StartsWith(":::", StringComparison.Ordinal))
            {
                var isClose = text.TrimEnd().Length == 3;
                if (isClose)
                {
                    if (containers.Count > 0)
                    {
                        var (start, startLine) = containers.Pop();
                        AddIfMultiline(foldings, start, line.EndOffset, "容器 " + (lineNumber - startLine - 1) + " 行");
                    }
                }
                else
                {
                    containers.Push((line.Offset, lineNumber));
                }

                continue;
            }

            var level = HeadingLevel(text);
            if (level == 0)
            {
                continue;
            }

            while (headings.Count > 0 && headings.Peek().Level >= level)
            {
                var (_, start, startLine) = headings.Pop();
                AddIfMultiline(foldings, start, document.GetLineByNumber(Math.Max(startLine, lineNumber - 1)).EndOffset, "章节");
            }

            headings.Push((level, line.Offset, lineNumber));
        }

        // 未闭合的结构折到文末：宁可多折一行，也不要让折叠区在编辑中途整段消失。
        while (containers.Count > 0)
        {
            var (start, _) = containers.Pop();
            AddIfMultiline(foldings, start, document.TextLength, "容器");
        }

        while (headings.Count > 0)
        {
            var (_, start, _) = headings.Pop();
            AddIfMultiline(foldings, start, document.TextLength, "章节");
        }

        manager.UpdateFoldings(foldings.OrderBy(f => f.StartOffset).ThenByDescending(f => f.EndOffset), -1);
    }

    private static void AddIfMultiline(List<NewFolding> foldings, int start, int end, string name)
    {
        if (end - start > 1)
        {
            foldings.Add(new NewFolding(start, end) { Name = name });
        }
    }

    private static int HeadingLevel(string text)
    {
        var level = 0;
        while (level < text.Length && text[level] == '#')
        {
            level++;
        }

        return level > 0 && level <= 6 && level < text.Length && char.IsWhiteSpace(text[level]) ? level : 0;
    }
}
