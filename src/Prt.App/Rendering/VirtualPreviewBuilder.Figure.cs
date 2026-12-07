using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Prt.Core.Syntax;

namespace Prt.App.Rendering;

// 插图块（FigureBlock）的虚拟预览呈现（VirtualPreviewBuilder 的 partial）。
//
// 外观与 FlowDocument 版（PreviewBuilder.Figure.cs / AppendFigure）严格一致：
// 图片（本地加载失败 / 远程地址则以占位卡片呈现）+ 「图N: 题注」+ 图下说明段落。
// 之所以要在虚拟预览里做真实渲染：降级卡片会把图片与题注藏成一行纯文本，
// 在那种卡片上说不题注编辑。
//
// 标记策略：题注元素单独打上源块标记，它是图块内**最内层**带标记的元素，
// 因此双击图片或双击题注都会命中原块并落到题注编辑面（图片本体按 D-8 只读）；
// 图下说明段落是独立子块，经 RenderBlock 渲染后天然获得就地编辑能力。
internal sealed partial class VirtualPreviewBuilder
{
    private FrameworkElement RenderFigure(FigureBlock figure)
    {
        var root = new StackPanel { Margin = new Thickness(0, 6, 0, 14) };

        // 图片与题注居中（与打印版一致），图下说明段落左对齐，故分两层容器承载。
        var media = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        media.Children.Add(RenderFigureMedia(figure));
        if (!string.IsNullOrEmpty(figure.Caption))
        {
            media.Children.Add(RenderFigureCaption(figure));
        }

        root.Children.Add(media);

        foreach (var child in figure.Children)
        {
            // 承载图片语法的那个段落已由上面的图片呈现，避免图片重复出现（与打印版同规则）。
            if (PreviewBuilder.IsImageOnlyParagraph(child))
            {
                continue;
            }

            root.Children.Add(RenderBlock(child));
        }

        return root;
    }

    /// <summary>图片本体：本地可加载则显示，否则以占位卡片呈现（与打印版同一呈现规则）。</summary>
    private FrameworkElement RenderFigureMedia(FigureBlock figure)
    {
        var image = _inlines.TryLoadImage(figure.Source);
        if (image is not null)
        {
            return new Image { Source = image, Stretch = Stretch.Uniform, MaxHeight = 460 };
        }

        return new Border
        {
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 14, 20, 14),
            Child = new TextBlock
            {
                Text = "[图片] " + (string.IsNullOrWhiteSpace(figure.Alt) ? figure.Source ?? string.Empty : figure.Alt),
                Foreground = _style.MutedText,
                TextWrapping = TextWrapping.Wrap,
            },
        };
    }

    /// <summary>
    /// 题注行，文字与打印版一致（`图N: 题注`）。
    /// <para>
    /// 单独打源块标记：它既是最内层命中点，也是就地编辑的挂载点——编辑面替换的就是这一行，
    /// 图片本体与图下说明段落都不受影响。
    /// </para>
    /// </summary>
    private FrameworkElement RenderFigureCaption(FigureBlock figure)
    {
        var caption = new TextBlock
        {
            Text = "图" + figure.AssignedNumber + ": " + figure.Caption,
            FontSize = 12.5,
            Foreground = _style.SubtleText,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };

        // 打标记的同时给出输入光标（有题注的插图才可编辑题注）。
        MarkEditableTarget(caption, figure);
        return caption;
    }
}
