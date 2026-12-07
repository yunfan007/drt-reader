using System.Windows;
using System.Windows.Media;
using Prt.Core;
using Prt.Core.Rendering;

namespace Prt.App.Rendering.EditSurface;

/// <summary>
/// 编辑面的「基线排版」：该块在**无任何行内格式**时的字体、字号、颜色。
/// <para>
/// 回读（<see cref="EditSurfaceReader"/>）判定「某段文字是否带格式」的方式是
/// 「与基线比较」而非「读绝对属性值」——因为标题块的字号/字重本身就与正文不同，
/// 那些差异来自块级样式，不应当被写成行内标记。
/// </para>
/// </summary>
internal sealed record EditSurfaceBaseline(
    FontWeight Weight,
    FontStyle FontStyle,
    double FontSize,
    FontFamily Family,
    Brush Foreground,
    Brush Background);

