using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Prt.Core.Syntax;

namespace Prt.App.Rendering;

// 公式与图表在虚拟预览里的真实呈现（VirtualPreviewBuilder 的 partial）。
// 与 FlowDocument 版共用 MathFormatter 与 PreviewBuilder.BuildChartElement，
// 避免「打印能看、屏幕只看降级卡」的两套观感。
internal sealed partial class VirtualPreviewBuilder
{
    private FrameworkElement RenderEquation(EquationBlock equation)
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 6),
        };

        var formula = new TextBlock
        {
            TextAlignment = TextAlignment.Center,
            FontSize = _style.BodyFontSize,
            Foreground = _style.Text,
            Padding = new Thickness(10, 8, 10, 8),
            Background = _style.Surface,
        };
        formula.Inlines.Add(MathFormatter.Build(
            equation.Source,
            _style.BodyFontSize,
            _style.Text,
            new FontFamily("Cambria Math, Segoe UI Symbol, " + _style.MonoFamily.Source)));
        if (!string.IsNullOrEmpty(equation.AssignedNumber))
        {
            formula.Inlines.Add(new Run("    (" + equation.AssignedNumber + ")")
            {
                FontSize = _style.BodyFontSize - 1,
                Foreground = _style.SubtleText,
            });
        }

        panel.Children.Add(formula);

        if (!string.IsNullOrEmpty(equation.Caption))
        {
            panel.Children.Add(new TextBlock
            {
                Text = "式(" + equation.AssignedNumber + "): " + equation.Caption,
                TextAlignment = TextAlignment.Center,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        return panel;
    }

    private FrameworkElement RenderChart(ChartBlock chart)
    {
        var host = _inlines.BuildChartElement(chart);
        host.HorizontalAlignment = HorizontalAlignment.Left;
        return host;
    }
}
