using System.Windows;
using System.Windows.Controls;

namespace Prt.App.Views;

/// <summary>
/// 「替换图片与说明文字」小窗（P4，§4.6 第 1 行）。
/// <para>
/// 只改源码里的**引用**（替代文字 / 路径 / 可选标题），不动图片文件本身——
/// 图片本体保持只读是刻意的（D-8）：本工具不裁切、不重编码、不联网取图。
/// </para>
/// </summary>
internal sealed class FigureImageWindow : Window
{
    private readonly TextBox _alt = new();
    private readonly TextBox _source = new();
    private readonly TextBox _title = new();

    public FigureImageWindow(string alt, string source, string title, Window? owner)
    {
        Title = "替换图片与说明文字（![alt](src)）";
        Owner = owner;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        _alt.Text = alt;
        _source.Text = source;
        _title.Text = title;

        Content = BuildContent();
    }

    /// <summary>确定后的取值（刻意不叫 <c>Result</c>：静态检查把 `.Result` 当作"可能在 UI 线程上阻塞"的软落点，
    /// 对话框的取值属性撞上这个名字会留下一条需要人工澄清的假告警）。</summary>
    public FigureImage? Image { get; private set; }

    private UIElement BuildContent()
    {
        var panel = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

        Add(panel, "替代文字（alt，图片读不出来时显示）", _alt);
        Add(panel, "图片路径（src，相对本文档或绝对路径）", _source);
        Add(panel, "悬停标题（可空）", _title);

        panel.Children.Add(new TextBlock
        {
            Text = "只改源码里的引用；图片文件本身不会被改动（本工具不裁切、不重编码、不联网取图）。\n"
                   + "插图宽度在《PRT 标准》9.4 里没有定义，因此本工具不提供该字段。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11d,
            Margin = new Thickness(0, 10, 0, 0),
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var ok = new Button { Content = "应用", Padding = new Thickness(16, 3, 16, 3), IsDefault = true };
        ok.Click += (_, _) =>
        {
            Image = new FigureImage(_alt.Text.Trim(), _source.Text.Trim(), _title.Text.Trim());
            DialogResult = true;
        };
        buttons.Children.Add(ok);

        var cancel = new Button
        {
            Content = "取消",
            Padding = new Thickness(16, 3, 16, 3),
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
        };
        cancel.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(cancel);

        panel.Children.Add(buttons);
        return panel;
    }

    private static void Add(Panel panel, string label, Control input)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 8, 0, 3),
            FontSize = 12d,
        });

        input.Margin = new Thickness(0);
        panel.Children.Add(input);
    }
}
