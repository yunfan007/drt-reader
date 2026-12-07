using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Prt.App.Views;

/// <summary>
/// Ctrl+G 的跳行小窗：一个数字框、两个按钮，回车即跳。
/// <para>
/// 不引第三方对话框库，也不复用查找条——跳行是"输入行号 → 回车"这一件事，
/// 多一个常驻控件就多一处需要维护的可见状态。
/// </para>
/// </summary>
public sealed class GoToLineDialog : Window
{
    private readonly TextBox _lineBox;

    public GoToLineDialog(int lineCount, int currentLine)
    {
        Title = "转到行";
        Width = 300;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        _lineBox = new TextBox
        {
            Text = currentLine.ToString(CultureInfo.InvariantCulture),
            MinWidth = 160,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _lineBox.SelectAll();

        var ok = new Button { Content = "转到", IsDefault = true, MinWidth = 72, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "取消", IsCancel = true, MinWidth = 72 };
        ok.Click += (_, _) => Accept();

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_lineBox);
        row.Children.Add(ok);
        row.Children.Add(cancel);

        var hint = new TextBlock
        {
            Text = "行号（1 – " + lineCount.ToString(CultureInfo.InvariantCulture) + "）",
            Margin = new Thickness(0, 0, 0, 8),
        };

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(hint);
        panel.Children.Add(row);
        Content = panel;

        Loaded += (_, _) =>
        {
            _lineBox.Focus();
            _lineBox.SelectAll();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Accept();
            }
        };
    }

    /// <summary>用户确认的 1 起行号。</summary>
    public int LineNumber { get; private set; }

    private void Accept()
    {
        if (!int.TryParse(_lineBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var line) || line < 1)
        {
            _lineBox.SelectAll();
            return;
        }

        LineNumber = line;
        DialogResult = true;
    }
}
