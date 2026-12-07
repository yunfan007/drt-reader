using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using Prt.Installer.Pages;
using System.Windows.Controls;
using System.Windows.Media;
using Prt.Installer.Install;

namespace Prt.Installer;

/// <summary>安装向导的四页。</summary>
internal enum Stage
{
    Welcome,
    Options,
    Progress,
    Done,
}
