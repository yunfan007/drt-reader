using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Syntax;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

// 表格渲染（VirtualPreviewBuilder 的 partial）。
//
// 表尾与对齐分隔行、跨行跨列都不进入行数据，因此这里以「展平后的行序号」为基准建占位矩阵，
// 外观与 FlowDocument 版（PreviewBuilder.Table.cs）保持一致——预览与打印不该长得不一样。
internal sealed partial class VirtualPreviewBuilder
{
    /// <summary>构建表格（表题 + 网格）。</summary>
    private FrameworkElement RenderTable(PrtBlock owner, TableModel model, string? caption, string? number)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };

        if (!string.IsNullOrEmpty(caption))
        {
            panel.Children.Add(new TextBlock
            {
                Text = (string.IsNullOrEmpty(number) ? string.Empty : "表" + number + ": ") + caption,
                TextAlignment = WpfTextAlignment.Center,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 6),
            });
        }

        panel.Children.Add(BuildTableGrid(owner, model));
        return panel;
    }

    /// <summary>
    /// 以 <see cref="Grid"/> 呈现表格：与 FlowDocument 版同理——WPF 原生 <c>Table</c> 不支持行跨，
    /// 而完整表格要求跨行与跨列并存，故统一用 Grid + 占位矩阵。
    /// </summary>
    private Grid BuildTableGrid(PrtBlock owner, TableModel model)
    {
        var columnCount = Math.Max(1, model.ColumnCount);
        var rows = FlattenRows(model);

        var grid = new Grid { Background = _style.PageBackground, SnapsToDevicePixels = true };
        for (var c = 0; c < columnCount; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 56 });
        }

        for (var r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var occupied = new bool[rows.Count, columnCount];
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            for (var c = 0; c < columnCount && c < row.Cells.Count; c++)
            {
                if (occupied[r, c])
                {
                    continue;
                }

                var cell = row.Cells[c];
                if (cell.IsCovered)
                {
                    continue;
                }

                var columnSpan = Math.Clamp(cell.ColumnSpan, 1, columnCount - c);
                var rowSpan = Math.Clamp(cell.RowSpan, 1, rows.Count - r);
                for (var rr = r; rr < r + rowSpan; rr++)
                {
                    for (var cc = c; cc < c + columnSpan && cc < columnCount; cc++)
                    {
                        occupied[rr, cc] = true;
                    }
                }

                var host = CreateCellHost(owner, model, cell, r, c, row.Section);
                Grid.SetRow(host, r);
                Grid.SetColumn(host, c);
                Grid.SetRowSpan(host, rowSpan);
                Grid.SetColumnSpan(host, columnSpan);
                grid.Children.Add(host);
            }
        }

        return grid;
    }

    /// <summary>把表头 / 表体 / 表尾展平为一个有序行列表（占位矩阵与单元格目标都按此序号）。</summary>
    private static List<TableRowData> FlattenRows(TableModel model)
    {
        var rows = new List<TableRowData>();
        rows.AddRange(model.HeaderRows);
        rows.AddRange(model.BodyRows);
        rows.AddRange(model.FooterRows);
        return rows;
    }

    /// <summary>
    /// 该表格能否做**单元格级编辑**。
    /// <para>
    /// 含合并（跨行 / 跨列 / `++` / `^^`）时，模型里的单元格数与源码分段数不再一一对应，
    /// 单元格定位必然错位——渲染侧据此不给输入光标，宿主侧据此拒绝进入编辑态。
    /// 判定只此一处，避免渲染与编辑两条路径各写一套规则。
    /// </para>
    /// </summary>
    internal static bool SupportsCellEditing(TableModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        foreach (var row in FlattenRows(model))
        {
            foreach (var cell in row.Cells)
            {
                if (cell.IsCovered || cell.IsMergeMarker || cell.ColumnSpan != 1 || cell.RowSpan != 1)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private Border CreateCellHost(
        PrtBlock owner,
        TableModel model,
        TableCellData cell,
        int rowIndex,
        int columnIndex,
        TableRowSection section)
    {
        var isHeader = section == TableRowSection.Header;
        var isFooter = section == TableRowSection.Footer;

        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = _style.Text,
            FontSize = _style.BodyFontSize,
            FontWeight = isHeader ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = ResolveAlignment(model, columnIndex),
        };
        _inlines.AppendInlines(text.Inlines, cell.Inlines);

        // 单元格元素单独打「块 + 行列」标记：就地编辑据此把编辑面挂进**这一个格子**。
        text.Tag = new TableCellTarget(owner, rowIndex, columnIndex);

        // 输入光标是「这一格能改」的提示；含合并的表格本就不能做单元格级编辑，保持箭头。
        text.Cursor = SupportsCellEditing(model) ? Cursors.IBeam : Cursors.Arrow;

        return new Border
        {
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(0, 0, 1, 1),
            Padding = new Thickness(8, 5, 8, 5),
            Background = isHeader || isFooter ? _style.Surface : _style.PageBackground,
            Child = text,
        };
    }

    private static WpfTextAlignment ResolveAlignment(TableModel model, int columnIndex)
    {
        var alignment = columnIndex < model.Alignments.Count ? model.Alignments[columnIndex] : null;
        return alignment switch
        {
            TableAlignment.Center => WpfTextAlignment.Center,
            TableAlignment.Right => WpfTextAlignment.Right,
            _ => WpfTextAlignment.Left,
        };
    }
}
