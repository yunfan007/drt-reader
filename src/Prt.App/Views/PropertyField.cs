using System.Globalization;
using Prt.Core;
using Prt.Core.Editing;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>属性面板里的一处字段。</summary>
/// <param name="Name">块头参数名（<see cref="PropertyFieldTarget.FreeText"/> 时无意义）。</param>
/// <param name="Label">界面标签。</param>
/// <param name="Kind">编辑方式。</param>
/// <param name="Value">当前值（布尔字段为 "true" / "false"）。</param>
/// <param name="Options">可选取值（仅 <see cref="PropertyFieldKind.Choice"/> 有意义）。</param>
/// <param name="BareFlag">写出时是否用裸标志（`toc` 而非 `toc="true"`）。</param>
/// <param name="Target">写回落点。</param>
internal sealed record PropertyField(
    string Name,
    string Label,
    PropertyFieldKind Kind,
    string Value,
    IReadOnlyList<string> Options,
    bool BareFlag,
    PropertyFieldTarget Target);
