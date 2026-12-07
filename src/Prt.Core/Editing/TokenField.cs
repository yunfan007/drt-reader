using System.Globalization;

namespace Prt.Core.Editing;

/// <summary>令牌载荷里的一处字段（P1「令牌 chip 化」的小面板据此生成输入框）。</summary>
/// <param name="Name">字段名（稳定契约，界面回调时用它定位，见 <see cref="EditTokenPayloads"/> 的类型注释）。</param>
/// <param name="Label">界面标签。</param>
/// <param name="Value">当前值。</param>
/// <param name="Required">是否必填（留空即拒绝写回）。</param>
public readonly record struct TokenField(string Name, string Label, string Value, bool Required);
