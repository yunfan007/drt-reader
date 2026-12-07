using System.Globalization;
using Prt.Core;
using Prt.Core.Editing;
using Prt.Core.Rendering;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>属性面板里一处字段的编辑方式。</summary>
internal enum PropertyFieldKind
{
    /// <summary>自由文本输入。</summary>
    Text,

    /// <summary>从固定取值中选一个（如编号样式、命名色）。</summary>
    Choice,

    /// <summary>勾选框（对应块头的标志参数：勾上=写出该标志，去掉=删除该标志）。</summary>
    Bool,
}
