using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Prt.Core;
using Prt.Core.Rendering;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using PrtTextAlignment = Prt.Core.TextAlignment;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

/// <summary>空文档占位：空白文档无任何正文块可命中，预览注入此占位项，双击即可在预览里输入首段。</summary>
internal sealed class EmptyDocumentHint : VirtualItemBase
{
    /// <summary>空文档占位标记的共享单例（命中测试据此识别，无需每次 new）。</summary>
    internal static readonly EmptyDocumentHint HintTag = new();
}
