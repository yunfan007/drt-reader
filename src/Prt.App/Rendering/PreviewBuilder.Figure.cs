using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Runtime;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

// 图 / 公式 / COMP / 未知块（PreviewBuilder 的 partial；拆分依据见《工程改进方案》§4.8 / D-06）。
internal sealed partial class PreviewBuilder
{
    // ─────────────────────────────── 图 / 公式 / COMP / 未知块 ───────────────────────────────

    private void AppendFigure(BlockCollection target, FigureBlock figure)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var source = TryLoadImage(figure.Source);
        if (source is not null)
        {
            stack.Children.Add(CreateResizableImage(source));
        }
        else
        {
            stack.Children.Add(new Border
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
            });
        }

        if (!string.IsNullOrEmpty(figure.Caption))
        {
            stack.Children.Add(new TextBlock
            {
                Text = "图" + figure.AssignedNumber + ": " + figure.Caption,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
            });
        }

        var host = new BlockUIContainer(stack) { Margin = new Thickness(0, 6, 0, 14) };
        RegisterAnchor(figure, host);
        target.Add(host);

        // 块体内承载图片语法的那个段落已在上方呈现，避免图片重复出现。
        foreach (var child in figure.Children)
        {
            if (IsImageOnlyParagraph(child))
            {
                continue;
            }
            AppendBlock(target, child);
        }
    }

    /// <summary>
    /// 判断段落是否仅承载图片语法（用于插图块去重：图片本体已由插图渲染呈现，段落不再重复呈现）。
    /// <para>internal：虚拟预览的插图渲染共用同一判定，避免两处规则分叉。</para>
    /// </summary>
    internal static bool IsImageOnlyParagraph(PrtBlock block)
    {
        if (block is not ParagraphBlock paragraph)
        {
            return false;
        }

        var hasImage = false;
        foreach (var inline in paragraph.Inlines)
        {
            switch (inline)
            {
                case LinkInline { IsImage: true }:
                    hasImage = true;
                    break;
                case TextInline text when string.IsNullOrWhiteSpace(text.Text):
                    break;
                case LineBreakInline:
                    break;
                default:
                    return false;
            }
        }

        return hasImage;
    }

    /// <summary>
    /// 可拖拽缩放的图片框。标准 8.4 的 figure 没有 width / height 参数，因此这里**只改当前视图**
    /// （不改源码、不写额外字段、不产生非标准属性）；双击恢复原始尺寸。这样"拖一下看大图"
    /// 不会把文档变成别的实现读不懂的样子。
    /// </summary>
    private FrameworkElement CreateResizableImage(BitmapSource source)
    {
        var image = new Image
        {
            Source = source,
            Stretch = Stretch.Uniform,
            MaxHeight = 460,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var frame = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        frame.Children.Add(image);

        var grip = new System.Windows.Controls.Primitives.Thumb
        {
            Width = 14,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = System.Windows.Input.Cursors.SizeNWSE,
            Background = _style.Border,
            Opacity = 0,
            ToolTip = "拖动缩放（仅当前视图；DRT 未定义图片尺寸）",
            Margin = new Thickness(0, 0, 2, 2),
        };
        Panel.SetZIndex(grip, 2);
        frame.Children.Add(grip);

        frame.MouseEnter += (_, _) => grip.Opacity = 0.85;
        frame.MouseLeave += (_, _) => grip.Opacity = 0;
        grip.DragDelta += (_, e) =>
        {
            var width = image.ActualWidth > 0 ? image.ActualWidth : image.Width;
            if (double.IsNaN(width) || width <= 0)
            {
                width = source.PixelWidth;
            }

            var height = image.ActualHeight > 0 ? image.ActualHeight : image.Height;
            if (double.IsNaN(height) || height <= 0)
            {
                height = source.PixelHeight;
            }

            var ratio = height / Math.Max(1d, width);
            var next = Math.Clamp(width + e.HorizontalChange, 64d, 960d);
            image.MaxHeight = double.PositiveInfinity;
            image.Width = next;
            image.Height = next * ratio;
        };
        image.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2)
            {
                return;
            }

            image.Width = double.NaN;
            image.Height = double.NaN;
            image.MaxHeight = 460;
            e.Handled = true;
        };

        return frame;
    }

    private void AppendEquation(BlockCollection target, EquationBlock equation)
    {
        var paragraph = new Paragraph
        {
            FontFamily = _style.MonoFamily,
            FontSize = _style.BodyFontSize,
            TextAlignment = WpfTextAlignment.Center,
            Background = _style.Surface,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 6, 0, 6),
            Foreground = _style.Text,
        };
        paragraph.Inlines.Add(MathFormatter.Build(
            equation.Source,
            _style.BodyFontSize,
            _style.Text,
            new FontFamily("Cambria Math, Segoe UI Symbol, " + _style.MonoFamily.Source)));
        if (!string.IsNullOrEmpty(equation.AssignedNumber))
        {
            paragraph.Inlines.Add(new Run("    (" + equation.AssignedNumber + ")")
            {
                FontSize = _style.BodyFontSize - 1,
                Foreground = _style.SubtleText,
            });
        }

        RegisterAnchor(equation, paragraph);
        target.Add(paragraph);

        if (!string.IsNullOrEmpty(equation.Caption))
        {
            target.Add(new Paragraph(new Run("式(" + equation.AssignedNumber + "): " + equation.Caption))
            {
                TextAlignment = WpfTextAlignment.Center,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                Margin = new Thickness(0, 0, 0, 14),
            });
        }
    }

    private void AppendComputation(BlockCollection target, ComputationBlock block)
    {
        var section = new Section
        {
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 14),
        };

        // 交互组件（15.8）：流文档路径（打印 / 导出 / 自检快照）只呈现控件外观，
        // 事件回调为 null——打印出来的纸不会响应点击，外观仍与屏幕一致。
        if (ComponentLookup?.Invoke(block) is { } component)
        {
            var echo = ComponentValue?.Invoke(component);
            var control = ComponentControlFactory.Create(component, echo, RaiseEvent, _style);
            section.Blocks.Add(new BlockUIContainer(control) { Margin = new Thickness(0) });
            section.Blocks.Add(new Paragraph(new Run(ComponentCaption(component)))
            {
                FontSize = 11,
                Foreground = _style.MutedText,
                Margin = new Thickness(0, 2, 0, 0),
            });
            target.Add(section);
            return;
        }

        section.Blocks.Add(new Paragraph(new Run(ComputationCaption(block)))
        {
            FontSize = 11.5,
            Foreground = _style.MutedText,
            Margin = new Thickness(0, 0, 0, 4),
        });

        section.Blocks.Add(new Paragraph(new Run(block.Source))
        {
            FontFamily = _style.MonoFamily,
            FontSize = 12.5,
            Foreground = _style.CodeText,
            Margin = new Thickness(0),
        });

        target.Add(section);
    }

    /// <summary>组件说明文字：类型、绑定目标、事件 → 处理器（与虚拟预览同一口径）。</summary>
    private static string ComponentCaption(PrtaComponent component)
    {
        var ui = component.Ui switch
        {
            "button" => "按钮",
            "input" => "输入框",
            "select" => "下拉选择",
            "checkbox" => "复选框",
            _ => component.Ui,
        };

        var parts = new List<string> { "交互组件（" + ui + "，" + component.Id + "）" };
        if (!string.IsNullOrWhiteSpace(component.Bind))
        {
            parts.Add("回显 " + component.Bind);
        }

        if (component.Events.Count > 0)
        {
            parts.Add(string.Join("、", component.Events.Select(pair => pair.Key + " → " + pair.Value)));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>
    /// 计算块的顶部说明。三类口径必须分开写：`run` / `func` 由计算引擎真执行，
    /// `set` / `if` / `loop` 不是标准构造（解析期已报 PRT0021），不能共用一句"不支持"。
    /// </summary>
    private static string ComputationCaption(ComputationBlock block) => block.Kind switch
    {
        ComputationKind.Run => "[计算] 运行块已由本实现的 PRTA 引擎执行；结果写在正文 `[[output:端口]]` 处，源码保留以便核对。",
        ComputationKind.Func => "[计算] 自编写函数块，只在被 `CALL` 时执行；源码保留以便核对。",
        _ => "`:::" + block.Kind.ToString().ToLowerInvariant() + "` 不是本标准定义的计算构造（12 章「唯一计算原则」），未执行；请改用 `::: run` + `EMIT` + `[[output:端口]]`。",
    };

    private void AppendUnknown(BlockCollection target, UnknownBlock block)
    {
        target.Add(new Paragraph(new Run(string.IsNullOrEmpty(block.Body) ? "[[未知块 " + block.TypeName + "]]" : block.Body))
        {
            FontFamily = _style.MonoFamily,
            FontSize = 12.5,
            Foreground = _style.MutedText,
            Background = _style.Surface,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 4, 0, 12),
        });
    }
}
