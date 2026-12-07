using System.Windows;
using System.Windows.Media;
using Prt.Core;
using Prt.Core.Rendering;

namespace Prt.App.Rendering.EditSurface;

/// <summary>编辑面的样式探测：把 WPF 的实际属性值反查回 PRT 的行内格式语义。</summary>
internal static class EditSurfaceProbe
{
    /// <summary>取画刷的实际颜色；非纯色画刷返回 false。</summary>
    public static bool TryGetColor(Brush? brush, out Color color)
    {
        if (brush is SolidColorBrush solid)
        {
            color = solid.Color;
            return true;
        }

        color = Colors.Transparent;
        return false;
    }

    /// <summary>两个画刷的颜色是否相同（WPF 画刷的值语义不可靠，统一比颜色）。</summary>
    public static bool SameBrush(Brush? left, Brush? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return TryGetColor(left, out var a) && TryGetColor(right, out var b) && a == b;
    }

    /// <summary>把画刷反查为命名色（命名色之间存在同色值，取枚举中的首个匹配）。</summary>
    public static bool TryMatchNamedColor(Brush? brush, out NamedColor color)
    {
        color = NamedColor.Black;
        if (!TryGetColor(brush, out var actual))
        {
            return false;
        }

        foreach (var candidate in Enum.GetValues<NamedColor>())
        {
            if (PreviewStyle.NamedBrush(candidate).Color == actual)
            {
                color = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>把像素字号反查为字号档位；不在档位表内返回 false。</summary>
    public static bool TryMatchFontScale(double fontSize, out FontSizeScale scale)
    {
        foreach (var candidate in Enum.GetValues<FontSizeScale>())
        {
            if (Math.Abs(ColorPalette.FontSizePixel(candidate) - fontSize) < 0.01d)
            {
                scale = candidate;
                return true;
            }
        }

        scale = FontSizeScale.Normal;
        return false;
    }

    /// <summary>字体族是否相同（<see cref="FontFamily"/> 的相等性比其 Source 更可靠）。</summary>
    public static bool SameFamily(FontFamily? left, FontFamily? right)
        => left is not null
           && right is not null
           && string.Equals(left.Source, right.Source, StringComparison.OrdinalIgnoreCase);
}
