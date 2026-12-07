using System.Text;

namespace Prt.Core.Editing;

/// <summary>转义强度。</summary>
public enum EscapeMode
{
    /// <summary>
    /// 最小转义：只转义「能构成成对标记」的字符，源码可读性最好。
    /// 写回时优先采用；若回读校验不通过再升级到 <see cref="Aggressive"/>。
    /// </summary>
    Minimal,

    /// <summary>全量转义：转义全部保留符号，最不容易被误解析，代价是源码中反斜杠较多。</summary>
    Aggressive,
}
