using System.Windows;
using System.Windows.Controls;

namespace Prt.App.Views;

/// <summary>
/// 「文档属性」窗口（P4，§4.7 第 1 行）：编辑文首 `::: meta` 的标题 / 主题 / 语言 / 严格模式 / 作者 / 日期。
/// <para>
/// 与令牌载荷面板同一形态（独立模态小窗 + 一字段一行）：属性面板管的是**块头行**，
/// 而 `meta` 是**文首一整块**，两者的写回区间完全不同，混在一起会让"改这一行"的语义含糊。
/// 写回逻辑在 <c>DocumentView.ApplyDocumentProperties</c>：只动已知键，其余行（含 `custom.*`）原样保留。
/// </para>
/// </summary>
internal sealed class DocumentPropertiesWindow : Window
{
    private readonly TextBox _title = new();
    private readonly TextBox _subtitle = new();
    private readonly TextBox _authors = new();
    private readonly TextBox _date = new();
    private readonly TextBox _language = new();
    private readonly TextBox _theme = new();
    private readonly ComboBox _strict = new();

    public DocumentPropertiesWindow(DocumentProperties current, Window? owner)
    {
        ArgumentNullException.ThrowIfNull(current);

        Title = "文档属性（::: meta）";
        Owner = owner;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        _title.Text = current.Title;
        _subtitle.Text = current.Subtitle;
        _authors.Text = current.Authors;
        _date.Text = current.Date;
        _language.Text = current.Language;
        _theme.Text = current.Theme;

        _strict.Items.Add("（未声明，按渲染器配置）");
        _strict.Items.Add("严格模式");
        _strict.Items.Add("宽松模式");
        _strict.SelectedIndex = current.StrictText switch
        {
            "true" => 1,
            "false" => 2,
            _ => 0,
        };

        Content = BuildContent();
    }

    /// <summary>确定后的取值（刻意不叫 <c>Result</c>：静态检查把 `.Result` 当作"可能在 UI 线程上阻塞"的软落点，
    /// 对话框的取值属性撞上这个名字会留下一条需要人工澄清的假告警）。</summary>
    public DocumentProperties? Values { get; private set; }

    private UIElement BuildContent()
    {
        var panel = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

        Add(panel, "标题（title）", _title);
        Add(panel, "副标题（subtitle）", _subtitle);
        Add(panel, "作者（author，多人用逗号分隔）", _authors);
        Add(panel, "日期（date，YYYY-MM-DD）", _date);
        Add(panel, "语言（lang，如 zh-CN）", _language);
        Add(panel, "主题（theme）", _theme);
        Add(panel, "严格模式（strict）", _strict);

        panel.Children.Add(new TextBlock
        {
            Text = "留空＝删掉该项。只改这几项：`meta` 里其它键（含 `custom.*`、术语表）原样保留。",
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
            Values = new DocumentProperties(
                _title.Text.Trim(),
                _subtitle.Text.Trim(),
                _authors.Text.Trim(),
                _date.Text.Trim(),
                _language.Text.Trim(),
                _theme.Text.Trim(),
                _strict.SelectedIndex switch { 1 => "true", 2 => "false", _ => string.Empty });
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
