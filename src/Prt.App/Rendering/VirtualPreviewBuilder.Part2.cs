using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

/// <summary>
/// 虚拟预览的逐块渲染器（《虚拟化改造方案》M2a）。
/// <para>
/// 与 <see cref="PreviewBuilder"/>（整篇 <see cref="System.Windows.Documents.FlowDocument"/>，
/// 打印 / 导出 / 自检快照继续使用）并列：本类把「一个列表项」渲染成一块独立的
/// <see cref="FrameworkElement"/>，由 <see cref="Prt.App.Views.VirtualPreview"/> 的虚拟化面板
/// 只实例化视口内的若干项——滚动大文档时不再整篇参与 measure。
/// </para>
/// <para>
/// M2a 范围：段落 / 标题 / 分隔线 / 代码块 / 引用 / 列表（含任务清单复选框）为真实渲染；
/// 章节块按「标题 + 递归子块」最小真实渲染（结构块承载正文主体，降级卡片会把内容藏起来）；
/// 其余块降级为「类型标签 + 纯文本卡片」（内容不丢，样式化渲染在 M2b 补齐）。
/// 行内格式复用 <see cref="PreviewBuilder"/> 的行内渲染（单一实现），主题配色沿用
/// <see cref="PreviewStyle"/>——深色界面下预览随界面走深色的语义不变。
/// </para>
/// </summary>
internal sealed partial class VirtualPreviewBuilder
{
    private FrameworkElement RenderList(ListBlock block)
    {
        var panel = new StackPanel { Margin = new Thickness(18, 0, 0, 10) };
        for (var i = 0; i < block.Items.Count; i++)
        {
            var item = block.Items[i];

            // 标记列 + 内容列：内容列要能按宽度折行，必须用 Grid 的星号列
            //（横向 StackPanel 会以无限宽测量子级，折行因此失效）。
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (item.IsTask)
            {
                // 任务清单（EXT）：真实复选框，点击经回调写回源文本（与 FlowDocument 版同语义）。
                var taskLine = item.Line;
                var checkBox = new CheckBox
                {
                    IsChecked = item.IsChecked,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 6, 0),
                };
                checkBox.Checked += (_, _) => TaskToggleCallback?.Invoke(taskLine, true);
                checkBox.Unchecked += (_, _) => TaskToggleCallback?.Invoke(taskLine, false);
                Grid.SetColumn(checkBox, 0);
                row.Children.Add(checkBox);
            }
            else
            {
                var marker = new TextBlock
                {
                    Text = block.Ordered ? (block.StartNumber + i) + ". " : "• ",
                    Foreground = _style.SubtleText,
                    Margin = new Thickness(0, 0, 2, 0),
                };
                Grid.SetColumn(marker, 0);
                row.Children.Add(marker);
            }

            var content = BlockText(item.Inlines);

            // 条目正文元素由 BlockText 直接构造（不经过 RenderBlock），这里补打「元素 → 源块」标记，
            // 否则项内就地编辑无法定位到「这一条」，只能退化成替换整个列表。
            MarkEditableTarget(content, item);

            Grid.SetColumn(content, 1);
            row.Children.Add(content);
            panel.Children.Add(row);

            foreach (var child in item.Children)
            {
                var nested = RenderBlock(child);
                nested.Margin = new Thickness(18, 0, 0, nested.Margin.Bottom);
                panel.Children.Add(nested);
            }
        }
        return panel;
    }

    /// <summary>
    /// 语义块（提示框）：底色 + 左侧粗边 + 「类型名：标题」，外观与 FlowDocument 版（打印/导出）一致。
    /// <para>子块经 <see cref="RenderBlock"/> 渲染，因此其中的段落天然获得就地编辑能力。</para>
    /// </summary>
    private FrameworkElement RenderSemantic(SemanticBlock semantic)
    {
        var accent = _style.CalloutBorder(semantic.Kind);
        var panel = new StackPanel();

        var title = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            Foreground = accent,
            Margin = new Thickness(0, 0, 0, 4),
            TextWrapping = TextWrapping.Wrap,
        };
        title.Inlines.Add(new Run(SemanticNaming.Label(semantic.Kind)));
        if (!string.IsNullOrWhiteSpace(semantic.Title))
        {
            title.Inlines.Add(new Run("：" + semantic.Title));
        }

        panel.Children.Add(title);
        foreach (var child in semantic.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return new Border
        {
            Background = _style.CalloutBackground(semantic.Kind),
            BorderBrush = accent,
            BorderThickness = new Thickness(4, 1, 1, 1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 14),
            Child = panel,
        };
    }

    /// <summary>摘要块：浅底卡片 + 斜体，外观与 FlowDocument 版一致。</summary>
    private FrameworkElement RenderSummary(SummaryBlock summary)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "摘要",
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.SubtleText,
            Margin = new Thickness(0, 0, 0, 6),
        });

        foreach (var child in summary.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        return new Border
        {
            Background = _style.Surface,
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 14),
            Child = panel,
        };
    }

    /// <summary>布局块：分栏 / 折叠 / 标签页，外观与 FlowDocument 版一致。</summary>
    private FrameworkElement RenderLayout(LayoutBlock layout) => layout.Kind switch
    {
        LayoutKind.Columns => RenderColumns(layout),
        LayoutKind.Collapse => RenderCollapse(layout),
        LayoutKind.Tabs => RenderTabs(layout),
        _ => RenderDegrade(layout),
    };

    private FrameworkElement RenderColumns(LayoutBlock layout)
    {
        var items = layout.ColumnItems.Cast<PrtBlock>().ToList();
        var count = Math.Max(1, items.Count > 0 ? items.Count : layout.Columns);

        var grid = new Grid { Margin = new Thickness(0, 6, 0, 14) };
        for (var i = 0; i < count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (var i = 0; i < count; i++)
        {
            var host = new StackPanel();
            foreach (var child in BlocksOf(i < items.Count ? items[i] : null))
            {
                host.Children.Add(RenderBlock(child));
            }

            var column = new Border
            {
                BorderBrush = _style.Border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == count - 1 ? 0 : 4, 0),
                Child = host,
            };

            // 记录「渲染元素 → 栏块」：右键结构操作要能识别「这是第几栏」。
            // 注意不要用 i 越界访问：栏数可能回退到 layout.Columns。
            if (i < items.Count)
            {
                column.Tag = items[i];
            }

            Grid.SetColumn(column, i);
            grid.Children.Add(column);
        }

        return grid;
    }

    private FrameworkElement RenderCollapse(LayoutBlock layout)
    {
        var header = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(layout.Title) ? "折叠内容" : layout.Title,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.Text,
        };

        var host = new StackPanel();
        foreach (var child in layout.Children)
        {
            host.Children.Add(RenderBlock(child));
        }

        return new Expander
        {
            Header = header,
            IsExpanded = layout.DefaultOpen,
            Content = host,
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 10, 6),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 6, 0, 14),
        };
    }

    private FrameworkElement RenderTabs(LayoutBlock layout)
    {
        var tabControl = new TabControl
        {
            Background = _style.PageBackground,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 6, 0, 14),
        };

        foreach (var tab in layout.TabItems)
        {
            var host = new StackPanel();
            foreach (var child in tab.Children)
            {
                host.Children.Add(RenderBlock(child));
            }

            var headerText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(tab.Name) ? "标签" : tab.Name,
                ToolTip = "双击改名",
                VerticalAlignment = VerticalAlignment.Center,
            };

            var tabItem = new TabItem
            {
                Header = headerText,
                Content = host,
            };

            // P4（§4.5 第 2 行）：页签名**就地双击改名**——只认页签头那一条的双击，
            // 双击页签正文（内容区）不算（那里属于正文编辑）。
            if (TabHeaderDoubleClickCallback is { } onRename)
            {
                headerText.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2)
                    {
                        onRename(tab, tabItem);
                        e.Handled = true;
                    }
                };
            }

            // 记录「标签页 → 页签块」：右键结构操作要能识别「这是哪个页签」。
            tabItem.Tag = tab;
            tabControl.Items.Add(tabItem);
        }

        return tabControl;
    }

    /// <summary>样式块（`::: text`）：把颜色 / 字号 / 对齐 / 粗斜体 / 删除线下沉到内部的文本元素。</summary>
    private FrameworkElement RenderTextStyle(TextStyleBlock textStyle)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        foreach (var child in textStyle.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        if (textStyle.Color is { } color)
        {
            ApplyToTextBlocks(panel, text => text.Foreground = PreviewStyle.NamedBrush(color));
        }

        if (textStyle.Size is { } size)
        {
            ApplyToTextBlocks(panel, text => text.FontSize = ColorPalette.FontSizePixel(size));
        }

        if (textStyle.Align is { } alignment)
        {
            ApplyToTextBlocks(panel, text => text.TextAlignment = ToWpfAlignment(alignment));
        }

        if (textStyle.Bold)
        {
            ApplyToTextBlocks(panel, text => text.FontWeight = FontWeights.Bold);
        }

        if (textStyle.Italic)
        {
            ApplyToTextBlocks(panel, text => text.FontStyle = FontStyles.Italic);
        }

        if (textStyle.Strike)
        {
            ApplyToTextBlocks(panel, text => text.TextDecorations = TextDecorations.Strikethrough);
        }

        return panel;
    }

    private FrameworkElement RenderAlign(AlignBlock align)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        foreach (var child in align.Children)
        {
            panel.Children.Add(RenderBlock(child));
        }

        ApplyToTextBlocks(panel, text => text.TextAlignment = ToWpfAlignment(align.Align));
        return panel;
    }

    /// <summary>把一段设置下沉到子树里的全部文本元素（块级样式在虚拟预览中的等价手段）。</summary>
    private static void ApplyToTextBlocks(DependencyObject root, Action<TextBlock> apply)
    {
        if (root is TextBlock textBlock)
        {
            apply(textBlock);
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            ApplyToTextBlocks(VisualTreeHelper.GetChild(root, i), apply);
        }
    }

    /// <summary>取分栏 / 标签页子块的内部块；普通块即其自身。</summary>
    private static IEnumerable<PrtBlock> BlocksOf(PrtBlock? block) => block switch
    {
        ColumnBlock column => column.Children,
        TabBlock tab => tab.Children,
        null => Enumerable.Empty<PrtBlock>(),
        _ => new[] { block },
    };

    private static WpfTextAlignment ToWpfAlignment(PrtTextAlignment alignment) => alignment switch
    {
        PrtTextAlignment.Center => WpfTextAlignment.Center,
        PrtTextAlignment.Right => WpfTextAlignment.Right,
        PrtTextAlignment.Justify => WpfTextAlignment.Justify,
        _ => WpfTextAlignment.Left,
    };

    /// <summary>M2a 降级卡片：类型标签 + 纯文本（内容不丢，样式化渲染在 M2b 补齐）。</summary>
    private FrameworkElement RenderDegrade(PrtBlock block)
    {
        var (label, body) = Describe(block);
        return DegradeCard(label, body);
    }

    private FrameworkElement DegradeCard(string label, string body)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.MutedText,
            Margin = new Thickness(0, 0, 0, 3),
        });
        if (!string.IsNullOrWhiteSpace(body))
        {
            panel.Children.Add(new TextBlock
            {
                Text = body,
                FontSize = _style.BodyFontSize - 1,
                Foreground = _style.SubtleText,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        return new Border
        {
            Background = _style.Surface,
            BorderBrush = _style.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 12),
            Child = panel,
        };
    }

    /// <summary>
    /// 预览内目录明细的「全部展开」条目上限（与侧边栏大纲 <c>MainWindow.OutlineExpandAllLimit</c> 同一策略）：
    /// 条目不超过该值时直接展开明细；超过则默认收起为一行占位，点击展开——
    /// 实测 3001 条明细一次全量构建 + 布局 ≈ 2 秒 UI 停顿（首屏的主要停顿源），收起后打开大文档即零停顿。
    /// </summary>
    internal const int TocExpandAllLimit = 300;

    private FrameworkElement RenderToc(ContentsInline contents)
    {
        var entries = FilterToc(contents.Depth, contents.Mode);
        var panel = new StackPanel { Margin = new Thickness(12, 0, 0, 14) };
        if (entries.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "（目录：当前无已编号章节）",
                FontStyle = FontStyles.Italic,
                Foreground = _style.MutedText,
            });
            return panel;
        }

        // 小目录：直接展开明细（观感与 FlowDocument 版一致）。
        if (entries.Count <= TocExpandAllLimit)
        {
            foreach (var line in BuildTocEntryLines(entries))
            {
                panel.Children.Add(line);
            }

            return panel;
        }

        // 大目录：默认收起为一行占位，首次点击才构建明细（方案原文允许「展开为目录明细或保持占位」）。
        var summary = new TextBlock
        {
            Text = "目录（" + entries.Count + " 条，点击展开）",
            Foreground = _style.SubtleText,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent,   // 让整行（而非仅文字字形）可点
        };
        var holder = new ContentControl();
        var expanded = false;
        summary.MouseLeftButtonUp += (_, e) =>
        {
            if (expanded)
            {
                return;
            }

            expanded = true;
            var detail = new StackPanel();
            foreach (var line in BuildTocEntryLines(entries))
            {
                detail.Children.Add(line);
            }

            holder.Content = detail;
            summary.Text = "目录（" + entries.Count + " 条）";
            e.Handled = true;
        };
        panel.Children.Add(summary);
        panel.Children.Add(holder);
        return panel;
    }

    /// <summary>把目录条目构建为带缩进的可点击明细行（点击经 <see cref="AnchorLinkFallback"/> 滚动到目标块）。</summary>
    private IEnumerable<TextBlock> BuildTocEntryLines(List<TocEntry> entries)
    {
        foreach (var entry in entries)
        {
            var line = new TextBlock
            {
                Margin = new Thickness(Math.Max(0, entry.Level - 1) * 18, 1, 0, 1),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var text = string.IsNullOrWhiteSpace(entry.Number)
                ? entry.Title
                : entry.Number + " " + entry.Title;
            var link = new Hyperlink(new Run(text))
            {
                Foreground = _style.SubtleText,
                TextDecorations = null,
            };
            if (entry.Source is { } target)
            {
                var captured = target;
                link.Click += (_, e) =>
                {
                    AnchorLinkFallback?.Invoke(captured);
                    e.Handled = true;
                };
            }

            line.Inlines.Add(link);
            yield return line;
        }
    }

    private FrameworkElement RenderFootnotes(PrtDocument document)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 20, 0, 10) };
        panel.Children.Add(new Border { Height = 1, Background = _style.Border, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock
        {
            Text = "脚注",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = _style.SubtleText,
            Margin = new Thickness(0, 0, 0, 6),
        });
        foreach (var footnote in document.Structure.Footnotes)
        {
            panel.Children.Add(new TextBlock
            {
                Text = footnote.Number + ". " + footnote.Content,
                FontSize = 12.5,
                Foreground = _style.SubtleText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }
        return panel;
    }

}
