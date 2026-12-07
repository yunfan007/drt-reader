using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Rendering.EditSurface;

/// <summary>一次就地编辑的会话：编辑面根元素、编辑控件与基线排版。</summary>
internal sealed class EditSurfaceSession
{
    public EditSurfaceSession(
        FrameworkElement root,
        RichTextBox editor,
        EditSurfaceBaseline baseline,
        EditSurfaceKind kind = EditSurfaceKind.RichText,
        PlainTitleSource titleSource = PlainTitleSource.TitleParameterOrFreeText)
    {
        Root = root;
        Editor = editor;
        Baseline = baseline;
        Kind = kind;
        TitleSource = titleSource;
    }

    /// <summary>挂进列表容器根元素（标题块含编号前缀与分隔线）。</summary>
    public FrameworkElement Root { get; }

    /// <summary>真正的编辑控件（焦点、按键、内容读写都走它）。</summary>
    public RichTextBox Editor { get; }

    /// <summary>该编辑面的基线排版（回读判定格式用）。</summary>
    public EditSurfaceBaseline Baseline { get; }

    /// <summary>内容种类，决定提交时的写回路径。</summary>
    public EditSurfaceKind Kind { get; }

    /// <summary>纯文本标题的来源（仅 <see cref="EditSurfaceKind.PlainTitle"/> 有意义）。</summary>
    public PlainTitleSource TitleSource { get; }
}
