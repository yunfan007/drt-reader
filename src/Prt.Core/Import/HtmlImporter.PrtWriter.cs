using System.Text;
using System.Text.RegularExpressions;

namespace Prt.Core.Import;

public static partial class HtmlImporter
{
        /// <summary>行 / 块写入器：把 HTML 标签流累积成 PRT 文本。</summary>
        private sealed class PrtWriter
        {
            private readonly StringBuilder _output = new();
            private readonly StringBuilder _line = new();
            private readonly Stack<ListFrame> _lists = new();
            private readonly List<List<string>> _tableRows = new();
            private List<string>? _tableCells;
            private string _linkHref = string.Empty;
            private int _quoteDepth;
            private bool _inPre;
            private bool _lastTight;
    
            private sealed class ListFrame
            {
                public string Kind { get; init; } = "ul";
                public int Index { get; set; }
                public string SavedLiText { get; set; } = string.Empty;
                public List<List<string>> Children { get; } = new();
                public List<string> Output { get; } = new();
            }
    
            /// <summary>
            /// 行内格式标签：`strong/b`→`**`、`em/i`→`*`、`del/s/strike`→`~~`、`mark`→`==`、
            /// `code/tt/kbd/samp`→反引号、`sup`→`^`、`sub`→`~`。命中即处理返回 true。
            /// </summary>
            private bool HandleInlineFormatTag(string tag)
            {
                switch (tag)
                {
                    case "strong" or "b":
                        AppendInline("**");
                        return true;
                    case "em" or "i":
                        AppendInline("*");
                        return true;
                    case "del" or "s" or "strike":
                        AppendInline("~~");
                        return true;
                    case "mark":
                        AppendInline("==");
                        return true;
                    case "code" or "tt" or "kbd" or "samp":
                        AppendInline("`");
                        return true;
                    case "sup":
                        AppendInline("^");
                        return true;
                    case "sub":
                        AppendInline("~");
                        return true;
                    default:
                        return false;
                }
            }
    
            /// <summary>块级标签：表格行 / 单元格、标题、段落、引用、代码块、列表与条目。</summary>
            private bool HandleBlockTag(string tag, bool isClosing)
            {
                switch (tag)
                {
                    case "tr":
                        if (isClosing && _tableCells is { Count: > 0 })
                        {
                            _tableRows.Add(_tableCells);
                            _tableCells = null;
                        }
    
                        return true;
                    case "th" or "td":
                        if (isClosing)
                        {
                            _tableCells ??= [];
                            _tableCells.Add(FlushLine());
                        }
    
                        return true;
                    case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                        if (isClosing)
                        {
                            var text = FlushLine();
                            if (text.Length > 0)
                            {
                                var level = tag[1] - '0';
                                Commit(new string('#', level) + " " + text);
                            }
                        }
    
                        return true;
                    case "p":
                        if (isClosing)
                        {
                            if (_lists.Count > 0 && _line.Length > 0)
                            {
                                _line.Append(' ');
                            }
                            else
                            {
                                FlushPending();
                            }
                        }
    
                        return true;
                    case "blockquote":
                        ToggleBlockquote(isClosing);
                        return true;
                    case "pre":
                        TogglePre(isClosing);
                        return true;
                    case "ul" or "ol":
                        ToggleList(tag, isClosing);
                        return true;
                    case "li":
                        if (isClosing)
                        {
                            CloseListItem();
                        }
    
                        return true;
                    default:
                        return false;
                }
            }
    
            private void ToggleBlockquote(bool isClosing)
            {
                if (!isClosing)
                {
                    FlushPending();
                    if (_quoteDepth == 0)
                    {
                        EnsureBlankBefore();
                        _lastTight = false;
                    }
    
                    _quoteDepth++;
                    return;
                }
    
                FlushPending();
                if (_quoteDepth > 0)
                {
                    _quoteDepth--;
                }
    
                if (_quoteDepth == 0)
                {
                    EnsureBlankBefore();
                    _lastTight = false;
                }
            }
    
            private void TogglePre(bool isClosing)
            {
                if (!isClosing)
                {
                    FlushPending();
                    _inPre = true;
                    _line.Clear();
                    return;
                }
    
                _inPre = false;
                var content = _line.ToString().TrimEnd('\n', '\r');
                _line.Clear();
                var fence = FenceFor(content);
                Commit(fence + "\n" + content + "\n" + fence);
            }
    
            private static string FenceFor(string content)
            {
                var longest = 0;
                var run = 0;
                foreach (var ch in content)
                {
                    run = ch == '`' ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                }
    
                return new string('`', Math.Max(3, longest + 1));
            }
    
            private void ToggleList(string tag, bool isClosing)
            {
                if (!isClosing)
                {
                    if (_lists.Count > 0)
                    {
                        var parent = _lists.Peek();
                        var pending = FlushLine();
                        if (pending.Length > 0)
                        {
                            parent.SavedLiText = Combine(parent.SavedLiText, pending);
                        }
                    }
                    else
                    {
                        FlushPending();
                    }
    
                    _lists.Push(new ListFrame { Kind = tag });
                    return;
                }
    
                if (_lists.Count == 0)
                {
                    return;
                }
    
                var frame = _lists.Pop();
                if (frame.Output.Count == 0)
                {
                    return;
                }
    
                if (_lists.Count > 0)
                {
                    _lists.Peek().Children.Add(frame.Output);
                    return;
                }
    
                foreach (var line in frame.Output)
                {
                    Commit(line, tight: true);
                }
    
                if (_quoteDepth == 0)
                {
                    _output.Append('\n');
                }
    
                _lastTight = false;
            }
    
            private void CloseListItem()
            {
                var text = FlushLine();
                if (_lists.Count == 0)
                {
                    if (text.Length > 0)
                    {
                        Commit(text);
                    }
    
                    return;
                }
    
                var frame = _lists.Peek();
                if (frame.SavedLiText.Length > 0)
                {
                    text = Combine(frame.SavedLiText, text);
                    frame.SavedLiText = string.Empty;
                }
    
                if (text.Length == 0 && frame.Children.Count == 0)
                {
                    return;
                }
    
                var depth = Math.Max(0, _lists.Count - 1);
                var marker = "- ";
                if (frame.Kind == "ol")
                {
                    frame.Index++;
                    marker = frame.Index + ". ";
                }
    
                if (text.Length > 0)
                {
                    frame.Output.Add(new string(' ', depth * 2) + marker + text);
                }
    
                foreach (var chunk in frame.Children)
                {
                    frame.Output.AddRange(chunk);
                }
    
                frame.Children.Clear();
            }
    
            private static string Combine(string first, string second)
            {
                if (first.Length == 0)
                {
                    return second;
                }
    
                return second.Length == 0 ? first : first + " " + second;
            }
    
            public void HandleTag(string rawTag)
            {
                var isClosing = rawTag.StartsWith("</", StringComparison.Ordinal);
                var tag = TagName(rawTag);
    
                if (!isClosing && IsBlockStart(tag))
                {
                    FlushPending();
                }
    
                if (HandleInlineFormatTag(tag))
                {
                    return;
                }
    
                if (HandleBlockTag(tag, isClosing))
                {
                    return;
                }
    
                switch (tag)
                {
                    case "html" or "body" or "span" or "font" or "thead" or "tbody" or "tfoot" or "colgroup" or "col"
                        or "center" or "small" or "u":
                        break;
                    case "div" or "section" or "article" or "main" or "header" or "footer" or "aside" or "figure"
                        or "figcaption" or "dl" or "dt" or "dd" or "address":
                        if (isClosing)
                        {
                            FlushPending();
                        }
                        break;
                    case "table":
                        if (isClosing)
                        {
                            FlushTable();
                        }
                        else
                        {
                            _tableRows.Clear();
                            _tableCells = null;
                        }
                        break;
                    case "hr":
                        Commit("---");
                        break;
                    case "br":
                        if (!isClosing)
                        {
                            _line.Append('\n');
                        }
                        break;
                    case "a":
                        HandleAnchor(rawTag, isClosing);
                        break;
                    case "img":
                        if (!isClosing)
                        {
                            var src = Attr(rawTag, "src");
                            if (src.Length > 0)
                            {
                                _line.Append("![").Append(Attr(rawTag, "alt")).Append("](").Append(src).Append(')');
                            }
                        }
                        break;
                }
            }
    
            private void HandleAnchor(string rawTag, bool isClosing)
            {
                if (isClosing)
                {
                    if (_linkHref.Length > 0)
                    {
                        _line.Append("](").Append(_linkHref).Append(')');
                        _linkHref = string.Empty;
                    }
                }
                else
                {
                    _linkHref = Attr(rawTag, "href");
                    if (_linkHref.Length > 0)
                    {
                        _line.Append('[');
                    }
                }
            }
    
            private static bool IsBlockStart(string tag)
            {
                return tag is "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "blockquote" or "pre"
                    or "li" or "table" or "hr" or "div" or "section" or "article" or "main"
                    or "header" or "footer" or "aside" or "figure" or "figcaption" or "dl" or "dt" or "dd" or "address";
            }
    
            private void AppendInline(string marker)
            {
                if (!_inPre)
                {
                    _line.Append(marker);
                }
            }
    
            public void HandleText(string text)
            {
                var decoded = Decode(text);
                if (_inPre)
                {
                    _line.Append(decoded);
                    return;
                }
    
                var normalized = Whitespace.Replace(decoded, " ");
                if (normalized.Length == 0)
                {
                    return;
                }
    
                _line.Append(normalized);
            }
    
            private string FlushLine()
            {
                var text = _line.ToString().Trim();
                _line.Clear();
                return text;
            }
    
            private void FlushPending()
            {
                var pending = FlushLine();
                if (pending.Length > 0)
                {
                    Commit(pending);
                }
            }
    
            private void EnsureBlankBefore()
            {
                if (_output.Length == 0)
                {
                    return;
                }
    
                if (_output.Length >= 2
                    && _output[_output.Length - 1] == '\n'
                    && _output[_output.Length - 2] == '\n')
                {
                    return;
                }
    
                if (_output[_output.Length - 1] != '\n')
                {
                    _output.Append('\n');
                }
    
                _output.Append('\n');
            }
    
            private void Commit(string block, bool tight = false)
            {
                if (string.IsNullOrWhiteSpace(block))
                {
                    return;
                }
    
                var normalized = block.Replace("\r\n", "\n", StringComparison.Ordinal);
                var lines = normalized.Split('\n');
                if (_quoteDepth > 0)
                {
                    var prefix = string.Concat(Enumerable.Repeat("> ", _quoteDepth));
                    var quoted = string.Join("\n", lines.Select(line => prefix + line));
                    if (_output.Length > 0 && _output[_output.Length - 1] != '\n')
                    {
                        _output.Append('\n');
                    }
    
                    _output.Append(quoted).Append('\n');
                    return;
                }
    
                if (tight && _lastTight)
                {
                    _output.Append(normalized).Append('\n');
                    return;
                }
    
                EnsureBlankBefore();
                _output.Append(normalized).Append('\n');
                if (tight)
                {
                    _lastTight = true;
                    return;
                }
    
                _output.Append('\n');
                _lastTight = false;
            }
    
            private void FlushTable()
            {
                if (_tableRows.Count == 0)
                {
                    return;
                }
    
                var columns = _tableRows.Max(r => r.Count);
                var builder = new StringBuilder();
                for (var i = 0; i < _tableRows.Count; i++)
                {
                    var cells = _tableRows[i].Select(EscapeCell).ToList();
                    while (cells.Count < columns)
                    {
                        cells.Add(string.Empty);
                    }
    
                    builder.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                    if (i == 0)
                    {
                        builder.Append('|').Append(string.Concat(Enumerable.Repeat(" :-- |", columns))).Append('\n');
                    }
                }
    
                Commit(builder.ToString().TrimEnd('\n'));
                _tableRows.Clear();
            }
    
            private static string EscapeCell(string text) =>
                text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
    
            public string Finish()
            {
                FlushPending();
                FlushTable();
                return Regex.Replace(_output.ToString(), "\n{3,}", "\n\n").Trim();
            }
    
            private static string TagName(string rawTag)
            {
                var name = rawTag.TrimStart('<', '/').TrimEnd('>');
                var space = name.IndexOfAny([' ', '\t', '\n', '\r', '/']);
                if (space >= 0)
                {
                    name = name[..space];
                }
    
                return name.ToLowerInvariant();
            }
    
            private static string Attr(string rawTag, string name)
            {
                var match = Regex.Match(rawTag, name + "\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
                if (!match.Success)
                {
                    return string.Empty;
                }
    
                return Decode(match.Groups[2].Success ? match.Groups[2].Value
                    : match.Groups[3].Success ? match.Groups[3].Value
                    : match.Groups[4].Value);
            }
        }
    }

