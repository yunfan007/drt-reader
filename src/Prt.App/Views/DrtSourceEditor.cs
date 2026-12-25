using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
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
public partial class DrtSourceEditor : TextEditor
{
    /// <summary>行号栏与正文的字号联动下限 / 上限（Ctrl+滚轮）。</summary>
    private const double MinFontSize = 11d;
    private const double MaxFontSize = 22d;

    private readonly FoldingManager _foldingManager;
    private readonly DispatcherTimer _foldingTimer;
    private readonly BracketHighlightRenderer _bracketRenderer;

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
        _bracketRenderer = new BracketHighlightRenderer(TextArea.TextView);
        TextArea.TextView.BackgroundRenderers.Add(_bracketRenderer);
        TextArea.Caret.PositionChanged += (_, _) => UpdateBracketHighlight();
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
            // 文本变更后先把折叠标记清空，再由防抖定时器在布局稳定后重算。
            // FoldingManager 会把旧折叠按变更平移；折叠边距在下一次布局（如替换整块后
            // 立刻 ScrollToIndex → UpdateLayout）里就会拿这些偏移去查行号，而 TextView
            // 的行模型此刻还是旧的，越界偏移会在 FoldingMargin.OnRender 里抛
            // ArgumentOutOfRangeException。同步重算更糟：新偏移会立刻被旧行模型查询。
            // 清空后渲染阶段没有标记可查，等 Render/Layout 跑完再由 Background 定时器重建。
            _foldingManager.UpdateFoldings(Array.Empty<NewFolding>(), -1);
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

        // 折叠边距渲染时会拿折叠偏移去查 TextView 的行模型。文本刚改完、布局还没跑时，
        // 行模型还是旧文档的（行数更少）；若此时后台定时器抢先重建折叠，新偏移会越界。
        // 所以已加载时先把布局与可视行刷新到当前文档，再写折叠标记。
        if (IsLoaded)
        {
            UpdateLayout();
            TextArea.TextView.EnsureVisualLines();
        }

        DrtFoldingStrategy.UpdateFoldings(_foldingManager, Document);
    }

    /// <summary>光标停在括号上（或紧邻括号）时，高亮它与配对括号；找不到配对只高亮当前括号。</summary>
    private void UpdateBracketHighlight()
    {
        if (Document is null)
        {
            _bracketRenderer.Set(null, null);
            return;
        }

        var text = Document.Text;
        var offset = Math.Clamp(CaretOffset, 0, text.Length);
        var position = offset < text.Length && IsBracket(text[offset])
            ? offset
            : offset > 0 && IsBracket(text[offset - 1]) ? offset - 1 : -1;

        if (position < 0)
        {
            _bracketRenderer.Set(null, null);
            return;
        }

        var match = FindMatchingBracket(text, position);
        _bracketRenderer.Set(position, match < 0 ? null : match);
    }

    private static bool IsBracket(char c) => c is '(' or ')' or '[' or ']' or '{' or '}';

    /// <summary>自检用：返回与给定偏移处括号配对的另一个偏移；不配对返回 -1。</summary>
    internal int FindMatchingBracketForTest(int position)
        => Document is null || position < 0 || position >= Document.TextLength
            ? -1
            : FindMatchingBracket(Document.Text, position);

    /// <summary>按同类型配对扫描；跨行、跨块都算，遇到不配对的异型括号不打断。</summary>
    private static int FindMatchingBracket(string text, int position)
    {
        var open = text[position];
        var close = open switch
        {
            '(' => ')',
            '[' => ']',
            '{' => '}',
            ')' => '(',
            ']' => '[',
            '}' => '{',
            _ => '\0',
        };
        if (close == '\0')
        {
            return -1;
        }

        var forward = open is '(' or '[' or '{';
        var depth = 0;
        if (forward)
        {
            for (var i = position; i < text.Length; i++)
            {
                if (text[i] == open)
                {
                    depth++;
                }
                else if (text[i] == close && --depth == 0)
                {
                    return i;
                }
            }
        }
        else
        {
            for (var i = position; i >= 0; i--)
            {
                if (text[i] == open)
                {
                    depth++;
                }
                else if (text[i] == close && --depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// 编辑器快捷键：Ctrl+G 跳行、Ctrl+滚轮缩放、Ctrl+/ 切换行注释、
    /// Ctrl+D 复制当前行 / 选区、Ctrl+Shift+K 删除当前行。其余按键留给上层（查找、保存、命令分发）。
    /// </summary>
    private void OnEditorPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if (modifiers == System.Windows.Input.ModifierKeys.Control
            && e.Key is System.Windows.Input.Key.Oem2 or System.Windows.Input.Key.Divide)
        {
            e.Handled = ToggleLineComment();
            return;
        }

        if (modifiers == System.Windows.Input.ModifierKeys.Control && e.Key == System.Windows.Input.Key.D)
        {
            e.Handled = DuplicateSelectionOrLine();
            return;
        }

        if (modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)
            && e.Key == System.Windows.Input.Key.K)
        {
            e.Handled = DeleteCurrentLines();
            return;
        }

        if (e.Key == System.Windows.Input.Key.G && modifiers == System.Windows.Input.ModifierKeys.Control)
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

    /// <summary>括号配对高亮：在字符背景层画两个 1px 方框（不改变选区与文本）。</summary>
    private sealed class BracketHighlightRenderer : IBackgroundRenderer
    {
        private readonly TextView _view;
        private readonly Pen _pen;
        private TextSegment? _open;
        private TextSegment? _close;

        internal BracketHighlightRenderer(TextView view)
        {
            _view = view;
            var brush = ThemeBrush(AppPalette.ResourceKeys.Accent) ?? Brushes.DodgerBlue;
            _pen = new Pen(brush, 1);
            _pen.Freeze();
        }

        public KnownLayer Layer => KnownLayer.Selection;

        internal void Set(int? openOffset, int? closeOffset)
        {
            _open = openOffset is null or < 0 ? null : new TextSegment { StartOffset = openOffset.Value, Length = 1 };
            _close = closeOffset is null or < 0 ? null : new TextSegment { StartOffset = closeOffset.Value, Length = 1 };
            _view.InvalidateLayer(Layer);
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            DrawSegment(textView, drawingContext, _open);
            DrawSegment(textView, drawingContext, _close);
        }

        private void DrawSegment(TextView textView, DrawingContext drawingContext, TextSegment? segment)
        {
            if (segment is null || segment.StartOffset < 0 || segment.EndOffset > textView.Document.TextLength)
            {
                return;
            }

            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
            {
                drawingContext.DrawRectangle(null, _pen, new Rect(rect.Left, rect.Top, rect.Width, rect.Height));
            }
        }
    }
}

