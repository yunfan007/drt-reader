using System.Globalization;
using System.Text;
using Prt.Core.Rendering;

namespace Prt.Core.Editing;

/// <summary>
/// 写回落点：这段内容接下来会被**谁**解析——决定"行首标记"到底算不算结构（P1 的上下文判定）。
/// <para>
/// 之所以要区分：<c>- </c> / <c>&gt; </c> / <c>//</c> / 反引号围栏只在**块级解析**的**行首**才有语法含义。
/// 表格单元格、列表项正文的第 1 行只走行内解析，那里的行首标记就是普通文字——
/// 过去一律拒绝写回，属于把"守卫"用在了没有结构风险的位置。
/// </para>
/// </summary>
public enum MarkupTarget
{
    /// <summary>块级行：每一行都交给块级解析（顶层段落、围栏内的段落、引用块里的子块）。</summary>
    BlockLines,

    /// <summary>
    /// 列表项的正文：第 1 行前面还有列表标记（只走行内解析），续行走块级解析。
    /// 因此只校验第 2 行起的行首。
    /// </summary>
    ListItemBody,

    /// <summary>
    /// 只走行内解析的落点（表格单元格 / 标题）：行首标记无语法含义，且内容必须**单行**。
    /// </summary>
    InlineOnly,
}
