using System.Text.RegularExpressions;
using System.Windows.Controls;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P4（§4.6 第 1 行）：插图的"路径与属性可改，图片本体只读（D-8）"。
//
// 口径：
//   · 图片本体（像素）永远只读——本工具不裁切、不重编码，只改**源码里的引用**；
//   · 能改的是 `![alt](src)` 这一行（替代文字 + 路径）与块头参数（id / caption / align）；
//   · **宽度标准未定义**（9.4 只给 figure 定义 id / caption），不提供该字段——
//     宁可不给，也不写一个渲染器不认的参数（严格模式下未知参数是致命错误，标准 14.x）。
public partial class DocumentView : UserControl
{
    /// <summary>插图块体里的标准图片语法行（`![alt](src "可选标题")`）。</summary>
    private static readonly Regex ImageLinePattern = new(
        @"^\s*!\[(?<alt>[^\]]*)\]\((?<src>[^)\s]+)(?:\s+""(?<title>[^""]*)"")?\)\s*$",
        RegexOptions.Compiled);

    /// <summary>「替换图片与说明文字…」：改插图块体里的图片引用行。</summary>
    internal void ReplaceFigureImage(PrtBlock? block)
    {
        if (block is not FigureBlock figure)
        {
            StatusMessage?.Invoke(this, "请先右键点击一个插图块。");
            return;
        }

        if (!TryGetFigureImageLine(figure, out var lineNumber, out var alt, out var src, out var title, out var reason))
        {
            StatusMessage?.Invoke(this, "未写回：" + reason);
            return;
        }

        var window = new FigureImageWindow(alt, src, title, System.Windows.Window.GetWindow(this));
        if (window.ShowDialog() != true || window.Image is not { } values)
        {
            return;
        }

        var replacement = "![" + values.Alt + "](" + values.Source
                          + (values.Title.Length > 0 ? " \"" + values.Title + "\"" : string.Empty) + ")";
        if (!TryReplaceLine(lineNumber, replacement, out var writeReason))
        {
            StatusMessage?.Invoke(this, "未写回：" + writeReason);
            return;
        }

        StatusMessage?.Invoke(this, "已替换插图引用（一次撤销可回退）");
    }

    /// <summary>题注增删：写 `caption=` 参数（没有就补上，空值就删掉）。</summary>
    internal void SetFigureCaption(PrtBlock? block, bool remove)
    {
        if (block is not FigureBlock)
        {
            StatusMessage?.Invoke(this, "请先右键点击一个插图块。");
            return;
        }

        // `Value = null` 表示**删掉这个参数**（BlockHeaderWriter 的既定语义），
        // 传空串只会写成 `caption=""`——那是"有一个空题注"，不是"没有题注"。
        var update = new HeaderUpdate("caption", remove ? null : "题注");
        if (!ApplyBlockProperties(block, [update], freeText: null))
        {
            return;
        }

        StatusMessage?.Invoke(this, remove
            ? "已删除插图题注（一次撤销可回退）"
            : "已加上 `caption=题注`：双击题注处改写（一次撤销可回退）");
    }

    /// <summary>取插图块体里的图片行：行号、替代文字、路径、可选标题。</summary>
    private bool TryGetFigureImageLine(
        FigureBlock figure,
        out int lineNumber,
        out string alt,
        out string src,
        out string title,
        out string reason)
    {
        lineNumber = 0;
        alt = string.Empty;
        src = string.Empty;
        title = string.Empty;
        reason = string.Empty;

        var text = Editor.Text;
        var first = Math.Max(1, figure.Line);
        var last = Math.Max(first, figure.EndLine);
        for (var line = first; line <= last; line++)
        {
            var (start, length) = GetLineSpan(text, line);
            if (start < 0)
            {
                break;
            }

            var match = ImageLinePattern.Match(text.Substring(start, length));
            if (!match.Success)
            {
                continue;
            }

            lineNumber = line;
            alt = match.Groups["alt"].Value;
            src = match.Groups["src"].Value;
            title = match.Groups["title"].Success ? match.Groups["title"].Value : string.Empty;
            return true;
        }

        reason = "该插图块体里没有 `![alt](src)` 这一行（标准 9.4：figure 的块体就是一条图片语法）——"
                 + "请在源码栏确认块体内容";
        return false;
    }

    /// <summary>自检用：等价于在「替换图片」窗口里填好再点确定。</summary>
    internal bool ReplaceFigureImageForTest(PrtBlock? block, string alt, string src, string title, out string reason)
    {
        reason = string.Empty;
        if (block is not FigureBlock figure)
        {
            reason = "不是插图块";
            return false;
        }

        if (!TryGetFigureImageLine(figure, out var lineNumber, out _, out _, out _, out reason))
        {
            return false;
        }

        var replacement = "![" + alt + "](" + src
                          + (title.Length > 0 ? " \"" + title + "\"" : string.Empty) + ")";
        return TryReplaceLine(lineNumber, replacement, out reason);
    }

    /// <summary>自检用：读当前图片引用（替代文字 / 路径 / 标题）。</summary>
    internal bool TryReadFigureImageForTest(PrtBlock? block, out string alt, out string src, out string title)
    {
        alt = string.Empty;
        src = string.Empty;
        title = string.Empty;
        return block is FigureBlock figure
               && TryGetFigureImageLine(figure, out _, out alt, out src, out title, out _);
    }
}
