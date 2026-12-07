using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using Prt.Installer.Pages;
using System.Windows.Controls;
using System.Windows.Media;
using Prt.Installer.Install;

namespace Prt.Installer;

/// <summary>步骤条的一格（纯展示数据，故只放只读属性。</summary>
public sealed class StepItem
{
    public string Index { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Brush DotFill { get; set; } = Brushes.Transparent;
    public Brush DotStroke { get; set; } = Brushes.Transparent;
    public Brush DotForeground { get; set; } = Brushes.Transparent;
    public Brush BarFill { get; set; } = Brushes.Transparent;
    public Brush LabelColor { get; set; } = Brushes.Gray;
}
