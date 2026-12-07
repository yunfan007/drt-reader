using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Prta.Engine.Runtime;

namespace Prt.App.Rendering;

/// <summary>
/// 交互组件（<c>type="prtui"</c>，标准 15.8）的控件工厂：把四种 <c>ui</c> 值做成 WPF 表单控件。
/// <para>
/// **两种视图共用一份**：虚拟预览里控件可交互（点击/输入会触发事件调用），
/// 打印与导出走的是静态快照，此时不接事件但仍按同一外观呈现，避免两条路径长得不一样。
/// </para>
/// <para>
/// **不自动写回**（15.8.1）：控件只把用户操作变成事件载荷，绑定目标的值一律由处理器的
/// <c>EMIT</c> 决定；控件上的文字只是「回显值」或「组件值」。
/// </para>
/// </summary>
internal static class ComponentControlFactory
{
    /// <summary>按组件类型建控件。</summary>
    /// <param name="component">组件声明。</param>
    /// <param name="echo">绑定目标的当前值（回显）；无绑定或值缺失时为 <c>null</c>。</param>
    /// <param name="raise">事件回调：<c>(组件 id, 事件名, 载荷 value)</c>；为 <c>null</c> 时不接事件（静态呈现）。</param>
    /// <param name="style">当前预览样式。</param>
    public static FrameworkElement Create(
        PrtaComponent component,
        PrtaValue? echo,
        Action<string, string, PrtaValue>? raise,
        PreviewStyle style)
    {
        var label = string.IsNullOrWhiteSpace(component.Label) ? null : component.Label;
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 2, 0, 2),
        };

        if (label is not null && component.Ui != "button" && component.Ui != "checkbox")
        {
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = style.BodyFontSize - 0.5,
                Foreground = style.Text,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });
        }

        panel.Children.Add(component.Ui switch
        {
            "button" => CreateButton(component, label, raise, style),
            "input" => CreateInput(component, echo, label, raise, style),
            "checkbox" => CreateCheckBox(component, echo, label, raise, style),
            "select" => CreateSelect(component, echo, raise, style),
            _ => new TextBlock { Text = label ?? component.Id, Foreground = style.MutedText },
        });

        return panel;
    }

    private static Button CreateButton(
        PrtaComponent component,
        string? label,
        Action<string, string, PrtaValue>? raise,
        PreviewStyle style)
    {
        var button = new Button
        {
            Content = label ?? "按钮",
            Padding = new Thickness(14, 4, 14, 4),
            MinHeight = 28,
            FontSize = style.BodyFontSize - 0.5,
            Foreground = style.Text,
            Background = style.Surface,
            BorderBrush = style.Border,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            IsEnabled = raise is not null,
        };

        // click 的载荷 value 恒为 null（15.9 事件表）。
        button.Click += (_, _) => raise?.Invoke(component.Id, "click", PrtaValue.Null);
        return button;
    }

    private static TextBox CreateInput(
        PrtaComponent component,
        PrtaValue? echo,
        string? label,
        Action<string, string, PrtaValue>? raise,
        PreviewStyle style)
    {
        var box = new TextBox
        {
            Text = echo?.ToDisplayText() ?? string.Empty,
            MinWidth = 140,
            MinHeight = 26,
            Padding = new Thickness(6, 2, 6, 2),
            FontSize = style.BodyFontSize - 0.5,
            Foreground = style.Text,
            Background = style.Surface,
            BorderBrush = style.Border,
            IsEnabled = raise is not null,
        };

        // `value` 属性只是占位提示（15.8.1），不是组件值。
        if (label is null)
        {
            box.ToolTip = component.Id;
        }

        var submitted = false;
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            submitted = true;
            raise?.Invoke(component.Id, "submit", PrtaValue.FromString(box.Text));
            e.Handled = true;
        };

        // `change`：失焦提交；回车已按 submit 交付，不再重复发一次 change。
        box.LostFocus += (_, _) =>
        {
            if (submitted)
            {
                submitted = false;
                return;
            }

            raise?.Invoke(component.Id, "change", PrtaValue.FromString(box.Text));
        };

        return box;
    }

    private static CheckBox CreateCheckBox(
        PrtaComponent component,
        PrtaValue? echo,
        string? label,
        Action<string, string, PrtaValue>? raise,
        PreviewStyle style)
    {
        var checkedNow = echo is { Kind: PrtaValueKind.Boolean, Boolean: true };
        var box = new CheckBox
        {
            Content = label ?? component.Id,
            IsChecked = checkedNow,
            FontSize = style.BodyFontSize - 0.5,
            Foreground = style.Text,
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = raise is not null,
        };

        var initializing = true;
        box.Checked += (_, _) =>
        {
            if (!initializing)
            {
                raise?.Invoke(component.Id, "change", PrtaValue.FromBoolean(true));
            }
        };
        box.Unchecked += (_, _) =>
        {
            if (!initializing)
            {
                raise?.Invoke(component.Id, "change", PrtaValue.FromBoolean(false));
            }
        };

        initializing = false;
        return box;
    }

    private static ComboBox CreateSelect(
        PrtaComponent component,
        PrtaValue? echo,
        Action<string, string, PrtaValue>? raise,
        PreviewStyle style)
    {
        var combo = new ComboBox
        {
            MinWidth = 110,
            MinHeight = 26,
            FontSize = style.BodyFontSize - 0.5,
            Foreground = style.Text,
            Background = style.Surface,
            BorderBrush = style.Border,
            IsEnabled = raise is not null,
        };

        foreach (var option in component.Options)
        {
            combo.Items.Add(option);
        }

        var echoText = echo?.ToDisplayText();
        combo.SelectedItem = echoText is not null && component.Options.Contains(echoText)
            ? echoText
            : component.Options.Count > 0 ? component.Options[0] : null;

        var initializing = true;
        combo.SelectionChanged += (_, _) =>
        {
            if (!initializing && combo.SelectedItem is string selected)
            {
                raise?.Invoke(component.Id, "change", PrtaValue.FromString(selected));
            }
        };

        initializing = false;
        return combo;
    }
}
