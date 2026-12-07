namespace Prt.Core.Editing;

/// <summary>
/// 原子令牌：携带「原样写回的源码片段」与「编辑面显示文本」。
/// <para>
/// <see cref="Markup"/> 由投影阶段依节点数据重建（如 `[[ref:id]]`、`^[注文]`），
/// 写回时**逐字输出、不再转义**——它本身就是标记，转义会破坏语义。
/// </para>
/// </summary>
public sealed class EditToken
{
    public EditToken(EditTokenKind kind, string markup, string displayText)
    {
        ArgumentNullException.ThrowIfNull(markup);
        ArgumentNullException.ThrowIfNull(displayText);

        Kind = kind;
        Markup = markup;
        DisplayText = displayText;
    }

    /// <summary>令牌种类。</summary>
    public EditTokenKind Kind { get; }

    /// <summary>原样写回的源码片段。</summary>
    public string Markup { get; }

    /// <summary>编辑面中显示的文字（不参与写回）。</summary>
    public string DisplayText { get; }
}
