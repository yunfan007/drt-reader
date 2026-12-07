namespace Prt.Core.Editing;

/// <summary>中性编辑模型的行内种类。</summary>
public enum EditInlineKind
{
    /// <summary>普通文字（可携带格式、前景色、背景色与字号）。</summary>
    Text,

    /// <summary>链接：显示文字可编辑，目标地址由属性编辑承担。</summary>
    Link,

    /// <summary>原子令牌：源码形态无法由纯文本无损还原者，整体保留、整体删除。</summary>
    Token,
}
