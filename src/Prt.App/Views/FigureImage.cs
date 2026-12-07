using System.Windows;
using System.Windows.Controls;

namespace Prt.App.Views;

/// <summary>插图引用（`![alt](src "title")`）的编辑值。</summary>
internal sealed record FigureImage(string Alt, string Source, string Title);
