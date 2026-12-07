using System.Text;
using Prt.Core.Diagnostics;
using Prt.Core.Syntax;

namespace Prt.Core.Parsing;

/// <summary>
/// 行内标记解析器，实现《PRT 标准》第 7 章的行内语法与 6.4 节的歧义判定优先级。
/// <para>优先级（自上而下先命中者优先，标准 6.4）：转义 → 行内代码 → 双花括号插值 →
/// 单花括号术语链接 → 双波浪删除线 → 单波浪下标 → 双括号指令 → 方括号链接/图片 →
/// 双等号高亮 → 成对加号下划线 → 上标/脚注 → 内联注释 → 强调（三星/双星/单星/下划线）。</para>
/// </summary>
internal sealed partial class InlineParser
{
    private EmphasisInline? TryParseEmphasis(int index, int end, char marker, int column, out int consumed)
    {
        consumed = index;

        // 三星：加粗 + 斜体。
        if (marker == '*' && index + 2 < end && _text[index + 1] == '*' && _text[index + 2] == '*')
        {
            var close = _text.IndexOf("***", index + 3, StringComparison.Ordinal);
            if (close >= 0 && close < end && close > index + 3)
            {
                var node = new EmphasisInline { Bold = true, Italic = true, Line = _line, Column = column };
                node.Children.AddRange(ParseRange(index + 3, close));
                SetSpan(node, index, close + 3);
                consumed = close + 3;
                return node;
            }
        }

        // 双星：加粗。
        if (marker == '*' && index + 1 < end && _text[index + 1] == '*')
        {
            var close = _text.IndexOf("**", index + 2, StringComparison.Ordinal);
            if (close >= 0 && close < end && close > index + 2)
            {
                var node = new EmphasisInline { Bold = true, Line = _line, Column = column };
                node.Children.AddRange(ParseRange(index + 2, close));
                SetSpan(node, index, close + 2);
                consumed = close + 2;
                return node;
            }
        }

        // 单星或单下划线：斜体。
        var single = FindChar(marker, index + 1, end);
        if (single >= 0 && single > index + 1)
        {
            var node = new EmphasisInline { Italic = true, Line = _line, Column = column };
            node.Children.AddRange(ParseRange(index + 1, single));
            SetSpan(node, index, single + 1);
            consumed = single + 1;
            return node;
        }

        return null;
    }

    /// <summary>尝试解析链接 / 图片，**返回节点而不入列**（理由同 <see cref="TryParseEmphasis"/>）。</summary>
    private LinkInline? TryParseLink(int index, int end, bool isImage, int column, out int consumed)
    {
        consumed = index;
        var labelEnd = FindChar(']', index + 1, end);
        if (labelEnd < 0 || labelEnd + 1 >= end || _text[labelEnd + 1] != '(')
        {
            return null;
        }
        var urlEnd = FindChar(')', labelEnd + 2, end);
        if (urlEnd < 0)
        {
            return null;
        }

        var label = _text[(index + 1)..labelEnd];
        var url = _text[(labelEnd + 2)..urlEnd].Trim();

        consumed = urlEnd + 1;

        if (isImage)
        {
            var image = new LinkInline
            {
                IsImage = true,
                Alt = label,
                Url = url,
                Line = _line,
                Column = column,
            };
            // 图片的 `!` 前缀也是源码原样的一部分（主循环在 `!` 处调用本方法，index 指向 `[`）。
            SetSpan(image, index - 1, urlEnd + 1);
            return image;
        }

        var node = new LinkInline { Url = url, Line = _line, Column = column };
        node.Children.AddRange(ParseRange(index + 1, labelEnd));
        SetSpan(node, index, urlEnd + 1);
        return node;
    }

    /// <summary>查找下一个未被转义的指定字符。</summary>
    private int FindChar(char target, int from, int end)
    {
        for (var i = from; i < end; i++)
        {
            if (_text[i] == '\\')
            {
                i++;
                continue;
            }
            if (_text[i] == target)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>拆分「键 | 显示名」；兼容简写「键: 显示名」。</summary>
    private static (string Key, string? Display) SplitKeyAndDisplay(string inner)
    {
        var bar = inner.IndexOf('|', StringComparison.Ordinal);
        if (bar >= 0)
        {
            var key = inner[..bar].Trim();
            var display = inner[(bar + 1)..].Trim();
            return (key, display.Length == 0 ? null : display);
        }

        var colon = inner.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            var key = inner[..colon].Trim();
            var display = inner[(colon + 1)..].Trim();
            return (key, display.Length == 0 ? null : display);
        }

        return (inner.Trim(), null);
    }

    /// <summary>判断 `+` 之后是否紧跟键盘按键指令，若是则该 `+` 为组合键连接符。</summary>
    private bool IsKbdSeparatorAhead(int index, int end)
    {
        var from = index + 1;
        if (from + 5 > end)
        {
            return false;
        }
        return string.Compare(_text, from, "[[kbd", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private bool IsWordBoundaryBefore(int index, int start)
    {
        if (index <= start)
        {
            return true;
        }
        var prev = _text[index - 1];
        return char.IsWhiteSpace(prev) || char.IsPunctuation(prev) || char.IsSymbol(prev);
    }

    /// <summary>从 <paramref name="from"/> 起尝试匹配日期时间文本，返回匹配长度；0 表示不匹配。</summary>
    private int MatchDateShape(int from, int end)
    {
        // 依次尝试 19 / 16 / 10 三种长度（YYYY-MM-DD[THH:MM[:SS]]）。
        foreach (var length in new[] { 19, 16, 10 })
        {
            if (from + length > end)
            {
                continue;
            }
            var candidate = _text.Substring(from, length);
            if (ParsingHelpers.IsDateShape(candidate))
            {
                return length;
            }
        }
        return 0;
    }
}
