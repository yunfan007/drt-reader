using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// P4（§4.7 第 2 行）：目录指令 `[[contents]]` 的属性面板。
//
// 为什么做成"面板"而不是让用户去改源码：`[[contents depth=2 mode=numbered]]` 的参数顺序、
// 引号与大小写在标准里都允许，手写容易写歪；面板复用**既有的令牌载荷**通道
// （EditTokenPayloads.TryDescribe / TryBuild）——描述与重建只有一份实现，改完仍走回读自检。
public partial class DocumentView : UserControl
{
    /// <summary>文档里第一个目录指令（`[[contents …]]`）。</summary>
    private static readonly Regex ContentsTokenPattern = new(
        @"\[\[contents\b[^\]]*\]\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>打开目录指令的属性面板（没有目录指令时给出提示与一键插入）。</summary>
    internal bool ShowContentsProperties()
    {
        var text = Editor.Text;
        var match = ContentsTokenPattern.Match(text);
        if (!match.Success)
        {
            StatusMessage?.Invoke(this,
                "本文档没有目录指令：可在预览里右键「插入块」选目录片段，或直接写 `[[contents]]`。");
            return false;
        }

        if (!EditTokenPayloads.TryDescribe(EditTokenKind.Contents, match.Value, out var fields, out var reason))
        {
            StatusMessage?.Invoke(this, "改不了目录指令：" + reason);
            return false;
        }

        _tokenPanelOpen = true;
        try
        {
            var dialog = new TokenPayloadDialog("目录指令（[[contents]]）属性", fields, Window.GetWindow(this));
            if (dialog.ShowDialog() != true)
            {
                return false;
            }

            if (!EditTokenPayloads.TryBuild(
                    EditTokenKind.Contents,
                    dialog.Values,
                    null,
                    out var markup,
                    out _,
                    out reason))
            {
                StatusMessage?.Invoke(this, "未改动目录指令：" + reason);
                return false;
            }

            if (string.Equals(markup, match.Value, StringComparison.Ordinal))
            {
                StatusMessage?.Invoke(this, "目录指令没有变化");
                return false;
            }

            var updated = string.Concat(text.AsSpan(0, match.Index), markup, text.AsSpan(match.Index + match.Length));
            return ApplyBatchText(updated, "目录指令已改为 " + markup + "（一次撤销可回退）");
        }
        finally
        {
            _tokenPanelOpen = false;
        }
    }

    /// <summary>自检用：等价于在目录面板里填好再点确定。</summary>
    internal bool ApplyContentsPayloadForTest(int? depth, bool numbered, out string reason)
    {
        reason = string.Empty;
        var text = Editor.Text;
        var match = ContentsTokenPattern.Match(text);
        if (!match.Success)
        {
            reason = "文档里没有目录指令";
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["contents.depth"] = depth is { } value ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            ["contents.numbered"] = numbered ? "numbered" : string.Empty,
        };

        if (!EditTokenPayloads.TryBuild(EditTokenKind.Contents, values, null, out var markup, out _, out reason))
        {
            return false;
        }

        var updated = string.Concat(text.AsSpan(0, match.Index), markup, text.AsSpan(match.Index + match.Length));
        return ApplyBatchText(updated, "目录指令已改为 " + markup);
    }
}
