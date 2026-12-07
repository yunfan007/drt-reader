namespace Prt.Core.Editing;

/// <summary>
/// 中性行内编辑模型：编辑面与源码之间的唯一桥接形态。
/// <para>
/// 之所以不直接把 WPF 的 <c>FlowDocument</c> 当作中间态：本类型位于 <c>Prt.Core</c>，
/// 不依赖任何界面框架，从而「富文本 → PRT 标记」的全部规则都能脱离 UI 单测。
/// </para>
/// </summary>
public sealed class EditInline
{
    private EditInline(EditInlineKind kind)
    {
        Kind = kind;
    }

    /// <summary>行内种类。</summary>
    public EditInlineKind Kind { get; }

    /// <summary>可见文字（<see cref="EditInlineKind.Text"/> / <see cref="EditInlineKind.Link"/> 使用）。</summary>
    public string Text { get; private init; } = string.Empty;

    /// <summary>格式标志。</summary>
    public InlineFormat Format { get; private init; }

    /// <summary>前景色（`[[color:…]]`）；null 表示不设置。</summary>
    public NamedColor? Foreground { get; private init; }

    /// <summary>背景色（`[[bg:…]]`）；null 表示不设置。</summary>
    public NamedColor? Background { get; private init; }

    /// <summary>字号档位（`[[size:…]]`）；null 表示不设置。</summary>
    public FontSizeScale? Size { get; private init; }

    /// <summary>链接目标（<see cref="EditInlineKind.Link"/> 使用）。</summary>
    public string? LinkUrl { get; private init; }

    /// <summary>原子令牌（<see cref="EditInlineKind.Token"/> 使用）。</summary>
    public EditToken? Token { get; private init; }

    /// <summary>构造一段带格式的文字。</summary>
    public static EditInline NewText(
        string text,
        InlineFormat format = InlineFormat.None,
        NamedColor? foreground = null,
        NamedColor? background = null,
        FontSizeScale? size = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        return new EditInline(EditInlineKind.Text)
        {
            Text = text,
            Format = format,
            Foreground = foreground,
            Background = background,
            Size = size,
        };
    }

    /// <summary>构造一个链接。</summary>
    public static EditInline NewLink(string text, string url)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(url);

        return new EditInline(EditInlineKind.Link) { Text = text, LinkUrl = url };
    }

    /// <summary>构造一个原子令牌。</summary>
    public static EditInline NewToken(EditToken token)
    {
        ArgumentNullException.ThrowIfNull(token);

        return new EditInline(EditInlineKind.Token) { Token = token };
    }

    /// <summary>换行（段落内的软换行）。</summary>
    public static EditInline NewLineBreak() => NewText("\n");

    /// <summary>该行内是否为空内容（写回时可安全丢弃）。</summary>
    public bool IsEmpty => Kind switch
    {
        EditInlineKind.Token => false,
        EditInlineKind.Link => Text.Length == 0 && string.IsNullOrEmpty(LinkUrl),
        _ => Text.Length == 0 && Format == InlineFormat.None
             && Foreground is null && Background is null && Size is null,
    };
}
