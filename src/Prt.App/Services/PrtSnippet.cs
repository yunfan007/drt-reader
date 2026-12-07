using System.Text;

namespace Prt.App.Services;

/// <summary>
/// 可插入的 PRT 块片段（对应《PRT 标准》8.3 语义块、8.5 结构块与 8.2 基础块）。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Group">所属分组（用于右键菜单二级菜单）。</param>
/// <param name="Label">菜单显示名。</param>
/// <param name="Gesture">右侧灰字提示（围栏类型名）。</param>
/// <param name="OpenBlock">开始行 / 行前缀；可为空。</param>
/// <param name="CloseBlock">结束行；可为空。开始与结束同为空时视为「纯内容块」。</param>
/// <param name="Body">默认内容（每行以 <c>\n</c> 分隔，实际换行符在生成时按文档统一）。</param>
/// <param name="SelectTarget">插入后自动选中、便于直接覆盖输入的文本片段。</param>
internal sealed record PrtSnippet(
    string Id,
    string Group,
    string Label,
    string Gesture,
    string OpenBlock = "",
    string CloseBlock = "",
    string Body = "",
    string? SelectTarget = null,
    SnippetShape Shape = SnippetShape.Block);
