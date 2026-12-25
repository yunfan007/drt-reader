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
    /// 词数：连续的拉丁字母 / 数字算一个词，每个中日韩表意文字算一个词，
    /// 标点与空白不计。用于给中文为主、夹英文术语的文档一个稳定的规模参考。
    /// </summary>
    public static int CountWords(string text)
    {
        var words = 0;
        var inLatinWord = false;
        foreach (var c in text)
        {
            if (IsCjk(c))
            {
                words++;
                inLatinWord = false;
            }
            else if (char.IsLetterOrDigit(c) || c == '_')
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

    private static bool IsCjk(char c)
        => c is >= '\u3400' and <= '\u4DBF'
            or >= '\u4E00' and <= '\u9FFF'
            or >= '\uF900' and <= '\uFAFF';
}