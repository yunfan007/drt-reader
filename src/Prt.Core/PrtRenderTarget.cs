namespace Prt.Core;

/// <summary>输出目标（标准第 13 章）。本实现提供 HTML、纯文本、Markdown 三种导出。</summary>
public enum PrtRenderTarget
{
    Html,
    PlainText,
    Markdown,
}
