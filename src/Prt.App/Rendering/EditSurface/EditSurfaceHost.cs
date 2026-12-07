using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Prt.App.Rendering.EditSurface;

/// <summary>
/// 把编辑面**就地**挂进渲染树：把目标元素替换为编辑面，并返回可还原的委托。
/// <para>
/// 为什么不直接替换整个列表项内容：引用块、章节块、列表里的一段文字只是整项的一部分。
/// 若整项替换，用户点一个段落却会让整个引用框消失——既不符合「块级原地编辑」，
/// 也丢掉了上下文。因此这里只在**父容器里替换那一个元素**，其余部分原样保留。
/// </para>
/// </summary>
internal static class EditSurfaceHost
{
    /// <summary>
    /// 把 <paramref name="target"/> 就地替换为 <paramref name="replacement"/>。
    /// <para>返回 false 表示目标元素的父容器类型不在支持之列，调用方应改用「整项替换」。</para>
    /// </summary>
    public static bool TryReplace(FrameworkElement target, FrameworkElement replacement, out Action restore)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(replacement);

        restore = static () => { };

        switch (VisualTreeHelper.GetParent(target))
        {
            case Panel panel:
            {
                var index = panel.Children.IndexOf(target);
                if (index < 0)
                {
                    return false;
                }

                // 用「移除 + 插入」而不是 Children[index] = …：
                // 后者的 setter 会先校验索引处的既有子级，在本场景下会直接抛 ArgumentException。
                panel.Children.RemoveAt(index);
                panel.Children.Insert(index, replacement);
                restore = () => RestoreInPanel(panel, index, target, replacement);
                return true;
            }

            case Border border:
                border.Child = replacement;
                restore = () => border.Child = target;
                return true;

            case ContentControl contentControl:
                contentControl.Content = replacement;
                restore = () => contentControl.Content = target;
                return true;

            case Decorator decorator:
                decorator.Child = replacement;
                restore = () => decorator.Child = target;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// 还原面板中的替换。只在「当前挂的仍是编辑面」时才换回原元素——
    /// 若期间已发生重新渲染，面板里早就是别人了，此时硬换回去反而会破坏新内容。
    /// </summary>
    private static void RestoreInPanel(Panel panel, int index, FrameworkElement target, FrameworkElement replacement)
    {
        if (index >= panel.Children.Count || !ReferenceEquals(panel.Children[index], replacement))
        {
            return;
        }

        panel.Children.RemoveAt(index);
        panel.Children.Insert(index, target);
    }
}
