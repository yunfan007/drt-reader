namespace Prt.Core.Syntax;

/// <summary>键盘按键 `[[kbd:键名]]`（标准 7.3，CORE）。</summary>
public sealed class KbdInline : PrtInline
{
    public string Keys { get; set; } = string.Empty;
}
