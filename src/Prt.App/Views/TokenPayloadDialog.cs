using System.Windows;
using System.Windows.Controls;
using Prt.Core.Editing;

namespace Prt.App.Views;

/// <summary>
/// 令牌载荷的小面板（P1「令牌 chip 化」）：一格一个字段，确定后交回字段值，
/// 由 <see cref="EditTokenPayloads.TryBuild"/> 重建源码形态。
/// <para>
/// 为什么用独立小窗而不是就地浮层：编辑面是"失焦即提交"的（点别处就写回），
/// 浮层必须解决焦点归属；模态小窗把焦点明确交出去，并在会话里以 <c>_tokenPanelOpen</c>
/// 抑制一次失焦提交，语义反而更简单。载荷编辑不直接改源码——它只改编辑面里的 chip，
/// 真正的写回仍走提交时那条回读自检。
/// </para>
/// </summary>
internal sealed class TokenPayloadDialog : Window
{
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);

    public TokenPayloadDialog(string title, IReadOnlyList<TokenField> fields, Window? owner)
    {
        ArgumentNullException.ThrowIfNull(fields);

        _fields = fields;
        Title = title;
        Owner = owner;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        Content = BuildContent();
    }

    private readonly IReadOnlyList<TokenField> _fields;

    /// <summary>确定后的字段值（键为字段名）。</summary>
    public IReadOnlyDictionary<string, string> Values { get; private set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private UIElement BuildContent()
    {
        var panel = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

        foreach (var field in _fields)
        {
            panel.Children.Add(new TextBlock
            {
                Text = field.Label,
                Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 8, 0, 3),
                FontSize = 12d,
            });

            var box = new TextBox
            {
                Text = field.Value,
                Padding = new Thickness(6, 3, 6, 3),
                FontSize = 13d,
            };
            _boxes[field.Name] = box;
            panel.Children.Add(box);
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var cancel = new Button { Content = "取消", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var ok = new Button { Content = "确定", Padding = new Thickness(14, 4, 14, 4), IsDefault = true };
        ok.Click += (_, _) => Accept();
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);

        return panel;
    }

    private void Accept()
    {
        var values = new Dictionary<string, string>(_fields.Count, StringComparer.Ordinal);
        foreach (var field in _fields)
        {
            values[field.Name] = _boxes.TryGetValue(field.Name, out var box) ? box.Text : field.Value;
        }

        // 必填项留空时不关闭：把原因写在标题上，用户接着改（比弹二级提示更省事）。
        foreach (var field in _fields)
        {
            if (field.Required && values[field.Name].Trim().Length == 0)
            {
                Title = "「" + field.Label + "」不能为空";
                return;
            }
        }

        Values = values;
        DialogResult = true;
    }
}
