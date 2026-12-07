using System.Globalization;
using Prt.Core;
using Prt.Core.Editing;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>字段值写回块头的落点。</summary>
internal enum PropertyFieldTarget
{
    /// <summary>块头参数（`k="v"` 或裸标志）。</summary>
    Parameter,

    /// <summary>块头尾部的自由文本（`::: section 我的标题`）。</summary>
    FreeText,
}
