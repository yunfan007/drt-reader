using System.Windows;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Prt.App.Theming;
using WpfTextWrapping = System.Windows.TextWrapping;

namespace Prt.App.Views;

/// <summary>
/// 源码栏编辑器：AvalonEdit 的薄适配层。
/// <para>
/// 存在的唯一理由是**兼容旧调用面**：源码栏原先是一个裸 <see cref="System.Windows.Controls.TextBox"/>，
/// 25 个 partial 里有两百多处按 TextBox 的口径调它（<c>CaretIndex</c>、<c>TextWrapping</c>、
/// <c>SelectionChanged</c>）。这里把三处口径差异抹平，其余成员直接继承自
/// <see cref="TextEditor"/>，调用点一行不用改。
/// </para>
/// <para>
/// 适配的差异只有三条：
/// <list type="number">
///   <item><c>CaretIndex</c> → <c>CaretOffset</c>（同名不同名，语义一致，均为 0 起字符偏移）；</item>
///   <item><c>TextWrapping</c>（WPF 枚举）→ <c>WordWrap</c>（布尔），用依赖属性双向映射；</item>
///   <item><c>SelectionChanged</c> 事件由 <c>TextArea</c> 转发（TextEditor 本身不暴露）。</item>
/// </list>
/// </para>
/// <para>
/// 另外在这里集中装配编辑器应有的桌面能力：行号、当前行、DRT 语法高亮、容器折叠、
/// Ctrl+G 跳行、Ctrl+滚轮缩放。这些是"像代码编辑器"的基本盘，散在各 partial 里会重复。
/// </para>
/// </summary>
public class DrtSourceEditor : TextEditor
{
    /// <summary>行号栏与正文的字号联动下限 / 上限（Ctrl+滚轮）。</summary>
    private const double MinFontSize = 11d;
    private const double MaxFontSize = 22d;

    private readonly FoldingManager _foldingManager;
    private readonly DispatcherTimer _foldingTimer;

    /// <summary>选择变化（TextBox 口径的事件名）。</summary>
    public event EventHandler? SelectionChanged;

    public DrtSourceEditor()
    {
        ShowLineNumbers = true;
        LineNumbersForeground = ThemeBrush("App.SubtleText");
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.EnableRectangularSelection = true;
        Options.EnableTextDragDrop = true;
        Options.HighlightCurrentLine = true;
        Options.AllowScrollBelowDocument = true;
        Options.IndentationSize = 2;
        SyntaxHighlighting = DrtSourceHighlighting.Definition;

        _foldingManager = FoldingManager.Install(TextArea);
        _foldingTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(350),
        };
        _foldingTimer.Tick += (_, _) =>
        {
            _foldingTimer.Stop();
            UpdateFoldings();
        };

        TextChanged += (_, _) =>
        {
            _foldingTimer.Stop();
            _foldingTimer.Start();
        };

        TextArea.SelectionChanged += (_, _) => SelectionChanged?.Invoke(this, EventArgs.Empty);
        PreviewKeyDown += OnEditorPreviewKeyDown;
        PreviewMouseWheel += OnEditorPreviewMouseWheel;
        UpdateFoldings();
    }

    /// <summary>WPF TextBox 口径的光标位置（0 起字符偏移）。</summary>
    public int CaretIndex
    {
        get => CaretOffset;
        set => CaretOffset = Math.Clamp(value, 0, Document?.TextLength ?? 0);
    }

    /// <summary>WPF TextBox 口径的换行开关；映射到 AvalonEdit 的 <see cref="TextEditor.WordWrap"/>。</summary>
    public WpfTextWrapping TextWrapping
    {
        get => WordWrap ? WpfTextWrapping.Wrap : WpfTextWrapping.NoWrap;
        set => WordWrap = value != WpfTextWrapping.NoWrap;
    }

    /// <summary>该字符偏移所在的行号（0 起；越界钳到有效范围）。</summary>
    public int GetLineIndexFromCharacterIndex(int charIndex)
    {
        if (Document is null || Document.TextLength == 0)
        {
            return 0;
        }

        var offset = Math.Clamp(charIndex, 0, Document.TextLength);
        return Document.GetLineByOffset(offset).LineNumber - 1;
    }

    /// <summary>当前折叠区数量（自检用；折叠由后台防抖重算，测试里直接调 <see cref="UpdateFoldings"/>）。</summary>
    internal int FoldingCountForTest => _foldingManager.AllFoldings.Count();

    /// <summary>重新计算折叠区间（容器围栏与代码块）。</summary>
    public void UpdateFoldings()
    {
        if (Document is null)
        {
            return;
        }

        DrtFoldingStrategy.UpdateFoldings(_foldingManager, Document);
    }

    /// <summary>Ctrl+G 跳行；Ctrl+滚轮缩放。其余按键留给上层（查找、保存、命令分发）。</summary>
    private void OnEditorPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.G
            && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            e.Handled = true;
            var dialog = new GoToLineDialog(Document?.LineCount ?? 0, Document is null ? 1 : Document.GetLineByOffset(CaretOffset).LineNumber)
            {
                Owner = Window.GetWindow(this),
            };

            if (dialog.ShowDialog() == true)
            {
                var line = Math.Clamp(dialog.LineNumber, 1, Math.Max(1, Document?.LineCount ?? 1));
                var documentLine = Document?.GetLineByNumber(line);
                if (documentLine is not null)
                {
                    CaretOffset = documentLine.Offset;
                    ScrollToLine(line);
                    Focus();
                }
            }
        }
    }

    private void OnEditorPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control)
        {
            return;
        }

        e.Handled = true;
        var next = Math.Clamp(FontSize + (e.Delta > 0 ? 1 : -1), MinFontSize, MaxFontSize);
        FontSize = next;
    }

    private static System.Windows.Media.Brush? ThemeBrush(string key)
        => Application.Current?.TryFindResource(key) as System.Windows.Media.Brush;
}
