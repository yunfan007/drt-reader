namespace Prt.App.Models;

/// <summary>文档格式：决定可视化编辑时哪些功能合法。</summary>
public enum DocumentFileFormat
{
    /// <summary>PRT 原生格式（支持全部可视化功能）。</summary>
    Prt,

    /// <summary>Markdown 格式（可视化只提供 MD 合法的子集功能）。</summary>
    Markdown,
}
