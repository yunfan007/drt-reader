using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Runtime;

namespace Prt.App.Rendering;

// 交互组件（PRTUI，标准 15.8）在虚拟预览里的呈现与事件接线。
internal sealed partial class VirtualPreviewBuilder
{
    /// <summary>文档里的组件（按 id 索引）；为空时组件块按计算块降级呈现。</summary>
    public Func<ComputationBlock, PrtaComponent?>? ComponentLookup { get; set; }

    /// <summary>读组件回显值（绑定目标的当前值）；未设置时控件无回显。</summary>
    public Func<PrtaComponent, PrtaValue?>? ComponentValue { get; set; }

    /// <summary>事件回调：把用户操作交给宿主去走一次事件调用。为 <c>null</c> 时控件只读（静态呈现）。</summary>
    public Action<string, string, PrtaValue>? RaiseEvent { get; set; }

    /// <summary>
    /// 组件块：渲染成可操作控件，并附一行说明它绑定了什么、点击/输入会调用哪个处理器。
    /// <para>
    /// 组件块**不呈现源码**：块体应为空（15.8），把空壳源码框起来只会让人以为里面少了东西；
    /// 真正要核对的是「哪个控件、绑哪个目标、调哪个处理器」，这行说明给的就是这三件事。
    /// </para>
    /// </summary>
    private FrameworkElement RenderComponent(ComputationBlock block, PrtaComponent component)
    {
        var panel = new StackPanel
        {
            Margin = new Thickness(0, 2, 0, 10),
        };

        var echo = ComponentValue?.Invoke(component);

        // 由计算决定的显示态（15.8.1）：绑定值为 Boolean false 时隐藏；其余（含 null）照常显示，
        // 免得变量尚未建立时控件凭空消失、读者以为是文档坏了。
        var hidden = echo is { Kind: PrtaValueKind.Boolean, Boolean: false };
        var control = ComponentControlFactory.Create(component, echo, RaiseEvent, _style);
        control.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        panel.Children.Add(control);

        panel.Children.Add(new TextBlock
        {
            Text = ComponentCaption(component),
            FontSize = 11,
            Foreground = _style.MutedText,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });

        return panel;
    }

    /// <summary>组件下方的一行说明：类型、绑定目标、事件 → 处理器。</summary>
    private static string ComponentCaption(PrtaComponent component)
    {
        var ui = component.Ui switch
        {
            "button" => "按钮",
            "input" => "输入框",
            "select" => "下拉选择",
            "checkbox" => "复选框",
            _ => component.Ui,
        };

        var parts = new List<string> { "交互组件（" + ui + "，" + component.Id + "）" };
        if (!string.IsNullOrWhiteSpace(component.Bind))
        {
            parts.Add("回显 " + component.Bind);
        }

        if (component.Events.Count > 0)
        {
            parts.Add(string.Join("、", component.Events.Select(pair => pair.Key + " → " + pair.Value)));
        }

        return string.Join(" · ", parts);
    }
}
