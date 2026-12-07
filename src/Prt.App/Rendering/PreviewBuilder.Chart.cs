using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Prt.Core.Syntax;

namespace Prt.App.Rendering;

// 图表块（标准 8.4，EXT）：声明式数据 → 静态 WPF 图（柱 / 折线 / 饼）。
// 不引入第三方绘图库；颜色按标准 8.4 的系列色顺序取，轴与网格用页面边框色。
internal sealed partial class PreviewBuilder
{
    private static readonly Color[] ChartPalette =
    {
        Color.FromRgb(0x00, 0x78, 0xD4),
        Color.FromRgb(0x2B, 0x88, 0xC4),
        Color.FromRgb(0xE8, 0x6C, 0x00),
        Color.FromRgb(0x10, 0x7C, 0x10),
        Color.FromRgb(0x00, 0x8B, 0x8B),
        Color.FromRgb(0x87, 0x4E, 0xA8),
        Color.FromRgb(0x00, 0xB7, 0xC3),
        Color.FromRgb(0xC2, 0x39, 0xB0),
        Color.FromRgb(0x8B, 0x45, 0x13),
        Color.FromRgb(0x80, 0x00, 0x00),
        Color.FromRgb(0x80, 0x80, 0x00),
    };

    private void AppendChart(BlockCollection target, ChartBlock chart)
    {
        var host = BuildChartElement(chart);
        var container = new BlockUIContainer(host);
        RegisterAnchor(chart, container);
        target.Add(container);
    }

    /// <summary>构造图表的独立元素（虚拟预览与 FlowDocument 共用同一套绘制）。</summary>
    internal FrameworkElement BuildChartElement(ChartBlock chart)
    {
        var host = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        var title = new TextBlock
        {
            Text = chart.CategoryAxis,
            FontSize = _style.BodyFontSize - 1,
            Foreground = _style.SubtleText,
            Margin = new Thickness(0, 0, 0, 4),
        };
        host.Children.Add(title);

        var canvas = new Canvas { Width = 560, Height = 280, Background = Brushes.Transparent };
        // 画布按 560 逻辑像素绘制，再整体等比缩到可用宽度：分栏预览较窄时不会把右半张图裁掉。
        host.Children.Add(new Viewbox
        {
            Child = canvas,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MaxWidth = 560,
        });

        if (chart.Values.Count > 0)
        {
            switch (chart.ChartType)
            {
                case "line":
                    DrawLine(canvas, chart);
                    break;
                case "pie":
                    DrawPie(canvas, chart);
                    break;
                default:
                    DrawBars(canvas, chart);
                    break;
            }
        }
        else
        {
            host.Children.Add(new TextBlock { Text = "图表没有可绘制的数据", Foreground = _style.SubtleText });
        }

        host.Children.Add(BuildLegend(chart));

        if (!string.IsNullOrEmpty(chart.Caption))
        {
            host.Children.Add(new TextBlock
            {
                Text = "图" + chart.AssignedNumber + ": " + chart.Caption,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
            });
        }

        return host;
    }

    private void DrawBars(Canvas canvas, ChartBlock chart)
    {
        const double left = 48, top = 16, right = 16, bottom = 42;
        var width = canvas.Width - left - right;
        var height = canvas.Height - top - bottom;
        var max = Math.Max(1, MaxValue(chart));
        DrawAxes(canvas, left, top, width, height);

        var groups = Math.Max(1, chart.Categories.Count);
        var seriesCount = Math.Max(1, chart.Series.Count);
        var groupWidth = width / groups;
        var barWidth = Math.Max(3, groupWidth * 0.7 / seriesCount);

        for (var g = 0; g < chart.Categories.Count; g++)
        {
            var groupLeft = left + g * groupWidth + groupWidth * 0.15;
            for (var s = 0; s < seriesCount; s++)
            {
                var value = s < chart.Values[g].Length ? chart.Values[g][s] : 0;
                var barHeight = Math.Max(0, value / max * height);
                var rect = new Rectangle
                {
                    Width = barWidth,
                    Height = barHeight,
                    Fill = new SolidColorBrush(ChartPalette[s % ChartPalette.Length]),
                    RadiusX = 1,
                    RadiusY = 1,
                };
                Canvas.SetLeft(rect, groupLeft + s * barWidth);
                Canvas.SetTop(rect, top + height - barHeight);
                canvas.Children.Add(rect);
            }

            AddLabel(canvas, chart.Categories[g], left + g * groupWidth + groupWidth / 2, top + height + 6, true);
        }
    }

    private void DrawLine(Canvas canvas, ChartBlock chart)
    {
        const double left = 48, top = 16, right = 16, bottom = 42;
        var width = canvas.Width - left - right;
        var height = canvas.Height - top - bottom;
        var max = Math.Max(1, MaxValue(chart));
        DrawAxes(canvas, left, top, width, height);

        var groups = Math.Max(1, chart.Categories.Count - 1);
        for (var s = 0; s < chart.Series.Count; s++)
        {
            var points = new PointCollection();
            for (var g = 0; g < chart.Categories.Count; g++)
            {
                var value = s < chart.Values[g].Length ? chart.Values[g][s] : 0;
                var x = left + (chart.Categories.Count == 1 ? width / 2 : g * width / groups);
                var y = top + height - value / max * height;
                points.Add(new Point(x, y));
            }

            canvas.Children.Add(new Polyline
            {
                Points = points,
                Stroke = new SolidColorBrush(ChartPalette[s % ChartPalette.Length]),
                StrokeThickness = 2,
            });

            foreach (var point in points)
            {
                var dot = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = new SolidColorBrush(ChartPalette[s % ChartPalette.Length]),
                };
                Canvas.SetLeft(dot, point.X - 3);
                Canvas.SetTop(dot, point.Y - 3);
                canvas.Children.Add(dot);
            }
        }

        for (var g = 0; g < chart.Categories.Count; g++)
        {
            var x = left + (chart.Categories.Count == 1 ? width / 2 : g * width / groups);
            AddLabel(canvas, chart.Categories[g], x, top + height + 6, true);
        }
    }

    private void DrawPie(Canvas canvas, ChartBlock chart)
    {
        var cx = 150d;
        var cy = 135d;
        var radius = 100d;
        var values = new List<double>();
        foreach (var row in chart.Values)
        {
            values.Add(row.Length > 0 ? Math.Max(0, row[0]) : 0);
        }

        var total = 0d;
        foreach (var value in values)
        {
            total += value;
        }

        if (total <= 0)
        {
            return;
        }

        var angle = -90d;
        for (var i = 0; i < values.Count; i++)
        {
            var sweep = values[i] / total * 360d;
            var path = new Path
            {
                Fill = new SolidColorBrush(ChartPalette[i % ChartPalette.Length]),
                Data = Arc(cx, cy, radius, angle, sweep),
            };
            canvas.Children.Add(path);
            angle += sweep;
        }

        // 右侧图例（分类 → 值）
        var legend = new StackPanel { Margin = new Thickness(300, 40, 0, 0) };
        for (var i = 0; i < chart.Categories.Count; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            row.Children.Add(new Rectangle
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(ChartPalette[i % ChartPalette.Length]),
                Margin = new Thickness(0, 3, 6, 0),
            });
            row.Children.Add(new TextBlock
            {
                Text = chart.Categories[i] + "  " + values[i].ToString("0.##", CultureInfo.InvariantCulture),
                FontSize = 12,
                Foreground = _style.Text,
            });
            legend.Children.Add(row);
        }

        canvas.Children.Add(legend);
    }

    private static Geometry Arc(double cx, double cy, double radius, double startAngle, double sweep)
    {
        var start = PointOnCircle(cx, cy, radius, startAngle);
        var end = PointOnCircle(cx, cy, radius, startAngle + sweep);
        var figure = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
        figure.Segments.Add(new LineSegment(start, true));
        figure.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new Size(radius, radius),
            IsLargeArc = sweep > 180,
            SweepDirection = SweepDirection.Clockwise,
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    private static Point PointOnCircle(double cx, double cy, double radius, double angle)
    {
        var rad = angle * Math.PI / 180d;
        return new Point(cx + radius * Math.Cos(rad), cy + radius * Math.Sin(rad));
    }

    private static void DrawAxes(Canvas canvas, double left, double top, double width, double height)
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
        canvas.Children.Add(new Line { X1 = left, Y1 = top, X2 = left, Y2 = top + height, Stroke = brush, StrokeThickness = 1 });
        canvas.Children.Add(new Line { X1 = left, Y1 = top + height, X2 = left + width, Y2 = top + height, Stroke = brush, StrokeThickness = 1 });
    }

    private void AddLabel(Canvas canvas, string text, double centerX, double top, bool centered)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 11,
            Foreground = _style.SubtleText,
            TextAlignment = TextAlignment.Center,
        };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, centered ? centerX - label.DesiredSize.Width / 2 : centerX);
        Canvas.SetTop(label, top);
        canvas.Children.Add(label);
    }

    private FrameworkElement BuildLegend(ChartBlock chart)
    {
        var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < chart.Series.Count; i++)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            item.Children.Add(new Rectangle
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(ChartPalette[i % ChartPalette.Length]),
                Margin = new Thickness(0, 3, 5, 0),
            });
            item.Children.Add(new TextBlock { Text = chart.Series[i], FontSize = 11.5, Foreground = _style.SubtleText });
            legend.Children.Add(item);
        }

        return legend;
    }

    private static double MaxValue(ChartBlock chart)
    {
        var max = 0d;
        foreach (var row in chart.Values)
        {
            foreach (var value in row)
            {
                max = Math.Max(max, Math.Abs(value));
            }
        }

        return max;
    }
}
