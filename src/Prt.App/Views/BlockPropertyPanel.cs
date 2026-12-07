using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Prt.App.Rendering;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

/// <summary>
/// 块属性面板（需求 D-6）：浮在预览区右上角的卡片，字段随块类型而变。
/// <para>
/// 与「就地编辑」分开成两个入口，是刻意的：就地编辑面一旦失焦即提交，
/// 若把面板嵌进编辑态，点面板就会先把文字提交掉再弹面板，两者互相干扰。
/// 面板因此由预览右键菜单的「块属性…」独立调起，改完点「应用」一次性重写块头行。
/// </para>
/// <para>
/// 面板只负责**收集**用户意图（<see cref="Collect"/>），不碰源码——
/// 落笔由宿主交给 <see cref="BlockHeaderWriter"/> 完成，便于单独验证写回规则。
/// </para>
/// </summary>
internal sealed class BlockPropertyPanel : Border
{
    /// <summary>下拉项：显示文本与真实取值分开，空取值显示为「（默认）」。</summary>
    private sealed record ChoiceOption(string Text, string Value);

    /// <summary>一处字段的编辑器与取值方式。</summary>
    private sealed record FieldEditor(PropertyField Field, Func<string> Read);

    private readonly List<FieldEditor> _editors = new();

    public BlockPropertyPanel(
        PrtBlock block,
        IReadOnlyList<PropertyField> fields,
        PreviewStyle style,
        Action<IReadOnlyList<HeaderUpdate>, string?> apply,
        Action close,
        string? note = null)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(style);

        Background = style.Surface;
        BorderBrush = style.Border;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(12, 10, 12, 10);
        Margin = new Thickness(0, 12, 16, 0);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Width = 320;

        // Border 不是 Control，没有 FontFamily / FontSize / Foreground 属性；
        // 用 TextElement 的附加属性（可继承）统一设一次，面板内所有文字随之生效。
        TextElement.SetFontFamily(this, style.SansFamily);
        TextElement.SetFontSize(this, style.BodyFontSize - 0.5);
        TextElement.SetForeground(this, style.Text);

        var root = new StackPanel();

        root.Children.Add(new TextBlock
        {
            Text = "块属性 · " + BlockPropertyCatalog.TitleOf(block),
            FontWeight = FontWeights.SemiBold,
            Foreground = style.Heading,
            Margin = new Thickness(0, 0, 0, 8),
        });

        // 可选说明（例如公式 / 计算块按第 13 章降级呈现）：只作提示，不参与写回。
        if (!string.IsNullOrWhiteSpace(note))
        {
            root.Children.Add(new TextBlock
            {
                Text = note,
                TextWrapping = TextWrapping.Wrap,
                Foreground = style.MutedText,
                FontSize = Math.Max(10d, style.BodyFontSize - 1.5),
                Margin = new Thickness(0, 0, 0, 8),
            });
        }

        foreach (var field in fields)
        {
            root.Children.Add(BuildFieldRow(field, style));
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };

        var applyButton = new Button { Content = "应用", Padding = new Thickness(14, 3, 14, 3) };
        applyButton.Click += (_, _) =>
        {
            var (updates, freeText) = Collect();
            apply(updates, freeText);
        };
        buttons.Children.Add(applyButton);

        var closeButton = new Button { Content = "关闭", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(6, 0, 0, 0) };
        closeButton.Click += (_, _) => close();
        buttons.Children.Add(closeButton);

        root.Children.Add(buttons);
        Child = root;

        // Esc 关闭：与就地编辑的 Esc 语义一致（这里不涉及写回，源码不动）。
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                e.Handled = true;
                close();
            }
        };
    }

    /// <summary>
    /// 读取当前输入，转为块头的改写意图。
    /// <para>
    /// 与打开时的值相同则**不产生意图**——避免「点了应用，整行却被重写一遍」的无谓改动。
    /// 文本框被清空表示删掉该参数（回到默认），而不是写入空串。
    /// </para>
    /// </summary>
    public (IReadOnlyList<HeaderUpdate> Updates, string? FreeText) Collect()
    {
        var updates = new List<HeaderUpdate>();
        string? freeText = null;

        foreach (var editor in _editors)
        {
            var field = editor.Field;
            var value = editor.Read();

            if (field.Target == PropertyFieldTarget.FreeText)
            {
                if (!string.Equals(value, field.Value, StringComparison.Ordinal))
                {
                    freeText = value;
                }

                continue;
            }

            if (field.Kind == PropertyFieldKind.Bool)
            {
                var enabled = string.Equals(value, "true", StringComparison.Ordinal);
                var wasEnabled = string.Equals(field.Value, "true", StringComparison.Ordinal);
                if (enabled == wasEnabled)
                {
                    continue;
                }

                // 去掉勾选 = 删掉该标志（PRT 的标志参数「不存在」即假）。
                updates.Add(enabled
                    ? new HeaderUpdate(field.Name, "true", field.BareFlag)
                    : new HeaderUpdate(field.Name, null, field.BareFlag));
                continue;
            }

            if (string.Equals(value, field.Value, StringComparison.Ordinal))
            {
                continue;
            }

            updates.Add(value.Length == 0
                ? new HeaderUpdate(field.Name, null)
                : new HeaderUpdate(field.Name, value));
        }

        return (updates, freeText);
    }

    private FrameworkElement BuildFieldRow(PropertyField field, PreviewStyle style)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var label = new TextBlock
        {
            Text = field.Label,
            Foreground = style.MutedText,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetColumn(label, 0);
        row.Children.Add(label);

        FrameworkElement editor = field.Kind switch
        {
            PropertyFieldKind.Bool => BuildCheckBox(field),
            PropertyFieldKind.Choice => BuildComboBox(field),
            _ => BuildTextBox(field),
        };
        Grid.SetColumn(editor, 1);
        row.Children.Add(editor);

        return row;
    }

    private FrameworkElement BuildTextBox(PropertyField field)
    {
        var box = new TextBox
        {
            Text = field.Value,
            Padding = new Thickness(4, 2, 4, 2),
        };
        _editors.Add(new FieldEditor(field, () => box.Text.Trim()));
        return box;
    }

    private FrameworkElement BuildComboBox(PropertyField field)
    {
        var options = new List<ChoiceOption> { new("（默认）", string.Empty) };
        foreach (var option in field.Options)
        {
            options.Add(new ChoiceOption(option, option));
        }

        var combo = new ComboBox
        {
            ItemsSource = options,
            DisplayMemberPath = nameof(ChoiceOption.Text),
            SelectedValuePath = nameof(ChoiceOption.Value),
            SelectedValue = field.Value,
            Padding = new Thickness(4, 2, 4, 2),
        };

        if (combo.SelectedItem is null)
        {
            combo.SelectedIndex = 0;
        }

        _editors.Add(new FieldEditor(field, () => combo.SelectedValue as string ?? string.Empty));
        return combo;
    }

    private FrameworkElement BuildCheckBox(PropertyField field)
    {
        var box = new CheckBox
        {
            IsChecked = string.Equals(field.Value, "true", StringComparison.Ordinal),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _editors.Add(new FieldEditor(field, () => box.IsChecked == true ? "true" : "false"));
        return box;
    }
}
