using System.Windows;
using System.Windows.Controls;
using Prt.Core.Structure;

namespace Prt.App.Views;

/// <summary>
/// 脚注面板（P4，§4.7 第 3 行）：列出本文档的脚注，并新建一条插入到光标处（或落点块末尾）。
/// <para>
/// 本实现的脚注按标准的行内形态承载——`^[注文]`，编号由**出现顺序**自动生成
/// （<see cref="FootnoteEntry"/> 由结构解析器收集）。因此面板不提供"改编号"：
/// 编号是推导出来的，不是写死在源码里的。
/// </para>
/// </summary>
internal sealed class FootnotePanelWindow : Window
{
    private readonly TextBox _newFootnote = new();
    private readonly Window? _owner;

    public FootnotePanelWindow(IReadOnlyList<FootnoteEntry> footnotes, string insertTarget, Window? owner)
    {
        ArgumentNullException.ThrowIfNull(footnotes);

        _owner = owner;
        Title = "脚注";
        Owner = owner;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        Content = BuildContent(footnotes, insertTarget);
    }

    /// <summary>要插入的脚注正文；取消或没填时为 null。</summary>
    public string? InsertText { get; private set; }

    private UIElement BuildContent(IReadOnlyList<FootnoteEntry> footnotes, string insertTarget)
    {
        var panel = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

        panel.Children.Add(new TextBlock
        {
            Text = footnotes.Count == 0 ? "本文档还没有脚注。" : $"本文档共 {footnotes.Count} 条脚注：",
            FontSize = 12d,
        });

        if (footnotes.Count > 0)
        {
            var list = new ListBox { MaxHeight = 180, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var footnote in footnotes)
            {
                list.Items.Add($"[{footnote.Number}] {footnote.Content}");
            }

            panel.Children.Add(list);
        }

        panel.Children.Add(new TextBlock
        {
            Text = "新建脚注（插入位置：" + insertTarget + "）",
            FontSize = 12d,
            Margin = new Thickness(0, 10, 0, 3),
        });

        _newFootnote.Margin = new Thickness(0);
        panel.Children.Add(_newFootnote);

        panel.Children.Add(new TextBlock
        {
            Text = "脚注按行内形态就地声明：`^[注文]`（标准 7.2），编号由出现顺序自动生成。\n"
                   + "改已有脚注：在预览里双击那条脚注就地改（与其它令牌一致）。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11d,
            Margin = new Thickness(0, 8, 0, 0),
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var insert = new Button { Content = "插入脚注", Padding = new Thickness(16, 3, 16, 3), IsDefault = true };
        insert.Click += (_, _) =>
        {
            var text = _newFootnote.Text.Trim();
            if (text.Length == 0)
            {
                MessageBox.Show(this, "请先填写脚注内容。", "脚注", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            InsertText = text;
            DialogResult = true;
        };
        buttons.Children.Add(insert);

        var close = new Button
        {
            Content = "关闭",
            Padding = new Thickness(16, 3, 16, 3),
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
        };
        close.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(close);

        panel.Children.Add(buttons);
        return panel;
    }
}
