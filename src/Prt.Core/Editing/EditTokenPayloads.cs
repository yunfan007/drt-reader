using System.Globalization;

namespace Prt.Core.Editing;

/// <summary>
/// 原子令牌的**载荷读写**：把 `[[kbd:…]]` / `^[注文]` / `[[ref:…]]` / `{术语|显示}` /
/// `![替代](路径)` / `[[contents …]]` 拆成可编辑字段，再由字段重建源码形态。
/// <para>
/// 为什么要有它：令牌在编辑面里是"整体单元"，过去只能整体删除；chip 化之后要能改它的**载荷**，
/// 而各种令牌的分隔符、必填项、转义禁忌都不一样——把"拆"与"建"收在一处，界面只负责收集字段，
/// 写回仍然走同一条回读自检（<see cref="InlineMarkupWriter"/>）。
/// </para>
/// <para>
/// 字段名是稳定的界面契约：<c>kbd.keys</c> / <c>footnote.content</c> / <c>ref.target</c> /
/// <c>ref.display</c> / <c>term.key</c> / <c>term.display</c> / <c>image.url</c> / <c>image.alt</c> /
/// <c>contents.depth</c> / <c>contents.numbered</c>。
/// </para>
/// <para>
/// 插值与日期字面量**没有载荷**（它们的源码原文就是载荷本身，且按第 13 章必须逐字保留），
/// 因此两种令牌不可改载荷——调用方据此把面板置成只读。
/// </para>
/// </summary>
public static class EditTokenPayloads
{
    /// <summary>令牌在面板上的标题（中文名）。</summary>
    public static string TitleOf(EditTokenKind kind) => kind switch
    {
        EditTokenKind.Kbd => "键盘按键",
        EditTokenKind.Footnote => "脚注",
        EditTokenKind.Reference => "交叉引用",
        EditTokenKind.TermLink => "术语链接",
        EditTokenKind.Image => "插图",
        EditTokenKind.Contents => "目录",
        EditTokenKind.Interpolation => "插值（降级原文）",
        _ => "日期字面量",
    };

    /// <summary>该令牌是否可以改载荷。</summary>
    public static bool IsEditable(EditTokenKind kind)
        => kind is EditTokenKind.Kbd or EditTokenKind.Footnote or EditTokenKind.Reference
            or EditTokenKind.TermLink or EditTokenKind.Image or EditTokenKind.Contents;

    /// <summary>按源码形态拆出可编辑字段。失败时 <paramref name="reason"/> 为可读原因。</summary>
    public static bool TryDescribe(
        EditTokenKind kind,
        string markup,
        out IReadOnlyList<TokenField> fields,
        out string reason)
    {
        ArgumentNullException.ThrowIfNull(markup);

        fields = Array.Empty<TokenField>();
        reason = string.Empty;

        switch (kind)
        {
            case EditTokenKind.Kbd:
                return DescribeKbd(markup, out fields, out reason);

            case EditTokenKind.Footnote:
                return DescribeFootnote(markup, out fields, out reason);

            case EditTokenKind.Reference:
                return DescribeReference(markup, out fields, out reason);

            case EditTokenKind.TermLink:
                return DescribeTermLink(markup, out fields, out reason);

            case EditTokenKind.Image:
                return DescribeImage(markup, out fields, out reason);

            case EditTokenKind.Contents:
                return DescribeContentsToken(markup, out fields, out reason);

            default:
                reason = "该令牌的载荷就是源码原文，按标准必须逐字保留，不能改";
                return false;
        }
    }

    /// <summary>
    /// 由字段重建源码形态与 chip 显示文字。
    /// <para><paramref name="previousDisplay"/> 用于保留"不该由字段决定"的显示（如脚注序号）。</para>
    /// </summary>
    public static bool TryBuild(
        EditTokenKind kind,
        IReadOnlyDictionary<string, string> values,
        string? previousDisplay,
        out string markup,
        out string displayText,
        out string reason)
    {
        ArgumentNullException.ThrowIfNull(values);

        markup = string.Empty;
        displayText = previousDisplay ?? string.Empty;
        reason = string.Empty;

        switch (kind)
        {
            case EditTokenKind.Kbd:
                return BuildKbd(values, out markup, out displayText, out reason);

            case EditTokenKind.Footnote:
                return BuildFootnote(values, previousDisplay, out markup, out displayText, out reason);

            case EditTokenKind.Reference:
                return BuildReference(values, out markup, out displayText, out reason);

            case EditTokenKind.TermLink:
                return BuildTermLink(values, out markup, out displayText, out reason);

            case EditTokenKind.Image:
                return BuildImage(values, out markup, out displayText, out reason);

            case EditTokenKind.Contents:
                return BuildContents(values, previousDisplay, out markup, out displayText, out reason);

            default:
                reason = "该令牌的载荷就是源码原文，按标准必须逐字保留，不能改";
                return false;
        }
    }

    // ─────────────────────────────── 拆分（源码 → 字段） ───────────────────────────────

    private static bool DescribeKbd(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TryUnwrap(markup, "[[kbd:", "]]", out var keys, out reason))
        {
            return false;
        }

        fields = [new TokenField("kbd.keys", "按键", keys, Required: true)];
        return true;
    }

    private static bool DescribeFootnote(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TryUnwrap(markup, "^[", "]", out var content, out reason))
        {
            return false;
        }

        fields = [new TokenField("footnote.content", "注文", content, Required: true)];
        return true;
    }

    private static bool DescribeReference(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TryUnwrap(markup, "[[ref:", "]]", out var reference, out reason))
        {
            return false;
        }

        SplitOnce(reference, '|', out var target, out var display);
        fields =
        [
            new TokenField("ref.target", "目标 ID", target, Required: true),
            new TokenField("ref.display", "显示名（可空）", display, Required: false),
        ];
        return true;
    }

    private static bool DescribeTermLink(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TryUnwrap(markup, "{", "}", out var term, out reason))
        {
            return false;
        }

        SplitOnce(term, '|', out var key, out var display);
        fields =
        [
            new TokenField("term.key", "术语键", key, Required: true),
            new TokenField("term.display", "显示名（可空）", display, Required: false),
        ];
        return true;
    }

    private static bool DescribeImage(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TrySplitImage(markup, out var alt, out var url))
        {
            reason = "插图标记不是 `![替代文本](路径)` 形态";
            return false;
        }

        fields =
        [
            new TokenField("image.url", "图片路径", url, Required: true),
            new TokenField("image.alt", "替代文本（可空）", alt, Required: false),
        ];
        return true;
    }

    private static bool DescribeContentsToken(string markup, out IReadOnlyList<TokenField> fields, out string reason)
    {
        reason = string.Empty;
        fields = Array.Empty<TokenField>();
        if (!TryUnwrap(markup, "[[contents", "]]", out var args, out reason))
        {
            return false;
        }

        var depth = string.Empty;
        var numbered = string.Empty;
        foreach (var part in args.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            var name = part[..eq].Trim();
            var value = part[(eq + 1)..].Trim();
            if (string.Equals(name, "depth", StringComparison.OrdinalIgnoreCase))
            {
                depth = value;
            }
            else if (string.Equals(name, "mode", StringComparison.OrdinalIgnoreCase))
            {
                numbered = value;
            }
        }

        fields =
        [
            new TokenField("contents.depth", "层级上限（可空）", depth, Required: false),
            new TokenField("contents.numbered", "编号模式（填 numbered 即编号）", numbered, Required: false),
        ];
        return true;
    }

    // ─────────────────────────────── 重建（字段 → 源码） ───────────────────────────────

    private static bool BuildKbd(
        IReadOnlyDictionary<string, string> values,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = string.Empty;

        if (!TryTake(values, "kbd.keys", required: true, out var keys, out reason)
            || !TryValidateField(keys, "按键", [']', '\n', '\r', '|'], out reason))
        {
            return false;
        }

        markup = "[[kbd:" + keys + "]]";
        displayText = keys;
        return true;
    }

    private static bool BuildFootnote(
        IReadOnlyDictionary<string, string> values,
        string? previousDisplay,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = previousDisplay ?? "[注]";

        if (!TryTake(values, "footnote.content", required: true, out var note, out reason)
            || !TryValidateField(note, "注文", [']', '\n', '\r'], out reason))
        {
            return false;
        }

        markup = "^[" + note + "]";
        return true;
    }

    private static bool BuildReference(
        IReadOnlyDictionary<string, string> values,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = string.Empty;

        if (!TryTake(values, "ref.target", required: true, out var target, out reason)
            || !TryValidateField(target, "目标 ID", ['|', ']', '\n', '\r', ' ', '\t'], out reason)
            || !TryTake(values, "ref.display", required: false, out var display, out reason)
            || !TryValidateField(display, "显示名", ['|', ']', '\n', '\r'], out reason))
        {
            return false;
        }

        markup = "[[ref:" + target + (display.Length == 0 ? string.Empty : "|" + display) + "]]";
        displayText = display.Length > 0 ? display : target;
        return true;
    }

    private static bool BuildTermLink(
        IReadOnlyDictionary<string, string> values,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = string.Empty;

        if (!TryTake(values, "term.key", required: true, out var key, out reason)
            || !TryValidateField(key, "术语键", ['|', '}', '\n', '\r'], out reason)
            || !TryTake(values, "term.display", required: false, out var display, out reason)
            || !TryValidateField(display, "显示名", ['|', '}', '\n', '\r'], out reason))
        {
            return false;
        }

        markup = "{" + key + (display.Length == 0 ? string.Empty : "|" + display) + "}";
        displayText = display.Length > 0 ? display : key;
        return true;
    }

    private static bool BuildImage(
        IReadOnlyDictionary<string, string> values,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = string.Empty;

        if (!TryTake(values, "image.url", required: true, out var url, out reason)
            || !TryValidateField(url, "图片路径", ['(', ')', '\n', '\r', ' ', '\t'], out reason)
            || !TryTake(values, "image.alt", required: false, out var alt, out reason)
            || !TryValidateField(alt, "替代文本", [']', '\n', '\r'], out reason))
        {
            return false;
        }

        markup = "![" + alt + "](" + url + ")";
        displayText = string.IsNullOrWhiteSpace(alt) ? "[图片]" : "[图片: " + alt + "]";
        return true;
    }

    private static bool BuildContents(
        IReadOnlyDictionary<string, string> values,
        string? previousDisplay,
        out string markup,
        out string displayText,
        out string reason)
    {
        reason = string.Empty;
        markup = string.Empty;
        displayText = previousDisplay ?? "目录";

        if (!TryTake(values, "contents.depth", required: false, out var depthText, out reason)
            || !TryTake(values, "contents.numbered", required: false, out var numberedText, out reason))
        {
            return false;
        }

        var depth = depthText.Trim();
        if (depth.Length > 0
            && (!int.TryParse(depth, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0))
        {
            reason = "层级上限应是不小于 1 的整数";
            return false;
        }

        var args = string.Empty;
        if (depth.Length > 0)
        {
            args += " depth=" + depth;
        }

        if (string.Equals(numberedText.Trim(), "numbered", StringComparison.OrdinalIgnoreCase))
        {
            args += " mode=numbered";
        }

        markup = "[[contents" + args + "]]";
        return true;
    }

    // ─────────────────────────────── 通用工具 ───────────────────────────────

    /// <summary>去掉固定首尾包装；形态不符时给出可读原因。</summary>
    private static bool TryUnwrap(string markup, string prefix, string suffix, out string inner, out string reason)
    {
        reason = string.Empty;
        inner = string.Empty;

        if (!markup.StartsWith(prefix, StringComparison.Ordinal)
            || !markup.EndsWith(suffix, StringComparison.Ordinal)
            || markup.Length < prefix.Length + suffix.Length)
        {
            reason = "令牌源码形态与种类不符：「" + markup + "」";
            return false;
        }

        inner = markup[prefix.Length..^suffix.Length];
        return true;
    }

    /// <summary>在**第一个**分隔符处切分（补充文本里允许再出现该分隔符）。</summary>
    private static void SplitOnce(string text, char separator, out string left, out string right)
    {
        var index = text.IndexOf(separator, StringComparison.Ordinal);
        if (index < 0)
        {
            left = text;
            right = string.Empty;
            return;
        }

        left = text[..index];
        right = text[(index + 1)..];
    }

    /// <summary>拆 `![替代文本](路径)`：替代文本允许含方括号，故从**最后一个** `](` 处切。</summary>
    private static bool TrySplitImage(string markup, out string alt, out string url)
    {
        alt = string.Empty;
        url = string.Empty;

        if (!markup.StartsWith("![", StringComparison.Ordinal) || !markup.EndsWith(')'))
        {
            return false;
        }

        var separator = markup.LastIndexOf("](", StringComparison.Ordinal);
        if (separator < 2)
        {
            return false;
        }

        alt = markup[2..separator];
        url = markup[(separator + 2)..^1];
        return true;
    }

    /// <summary>取字段值；必填字段为空即拒绝。</summary>
    private static bool TryTake(
        IReadOnlyDictionary<string, string> values,
        string name,
        bool required,
        out string value,
        out string reason)
    {
        reason = string.Empty;

        var found = values.TryGetValue(name, out var raw) ? raw : null;
        value = found is not null ? found : string.Empty;

        if (required && value.Trim().Length == 0)
        {
            reason = "「" + name + "」不能为空";
            return false;
        }

        return true;
    }

    /// <summary>字段里出现分隔符或换行会破坏令牌语法（也会破坏块结构），一律拒绝。</summary>
    private static bool TryValidateField(string value, string label, char[] forbidden, out string reason)
    {
        reason = string.Empty;
        foreach (var c in forbidden)
        {
            if (value.Contains(c, StringComparison.Ordinal))
            {
                reason = "「" + label + "」里不能出现 `" + c + "`（会破坏令牌语法）";
                return false;
            }
        }

        return true;
    }
}
