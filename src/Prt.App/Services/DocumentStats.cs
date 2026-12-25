using System.Text;

namespace Prt.App.Services;

/// <summary>状态栏用的文档规模统计：字符数、行数、中英文混合词数（不改变文档内容）。</summary>
internal static class DocumentStats
{
    /// <summary>文本行数（与编辑器口径一致：空文本算 1 行，末尾换行也算一行）。</summary>
    public static int CountLines(string text)
    {
        var lines = 1;
        foreach (var c in text)
        {
            if (c == '\n')
            {
                lines++;
            }
        }

        return lines;
    }

    /// <summary>
    /// 词数：连续的拉丁字母 / 数字 / 下划线算一个词，每个中日韩表意文字（含扩展 B 及之后的增补平面）算一个词，
    /// 标点、空白与表情符号不计。按 Rune 遍历，代理对不会被拆成两个无效字符。
    /// </summary>
    public static int CountWords(string text)
    {
        var words = 0;
        var inLatinWord = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsCjk(rune))
            {
                words++;
                inLatinWord = false;
            }
            else if (Rune.IsLetterOrDigit(rune) || rune.Value == '_')
            {
                if (!inLatinWord)
                {
                    words++;
                    inLatinWord = true;
                }
            }
            else
            {
                inLatinWord = false;
            }
        }

        return words;
    }

    private static bool IsCjk(Rune rune)
        => rune.Value is >= 0x3400 and <= 0x4DBF
            or >= 0x4E00 and <= 0x9FFF
            or >= 0xF900 and <= 0xFAFF
            or >= 0x20000 and <= 0x2A6DF
            or >= 0x2A700 and <= 0x2B73F
            or >= 0x2B740 and <= 0x2B81F
            or >= 0x2B820 and <= 0x2CEAF
            or >= 0x2CEB0 and <= 0x2EE5F
            or >= 0x2F800 and <= 0x2FA1F
            or >= 0x30000 and <= 0x323AF;
}