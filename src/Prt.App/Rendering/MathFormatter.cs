using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Prt.App.Rendering;

/// <summary>
/// DRT 公式（8.4）的 LaTeX 最小子集排版器：上下标、分式、根式、希腊字母、
/// 常用运算 / 关系、定界符、matrix / pmatrix / bmatrix / cases / aligned、
/// \text 与常用空白。输出 WPF <see cref="Inline"/>，供预览与行内公式共用。
/// <para>
/// 不追求 TeX 完整排版：子集外的命令按字面输出，保证源码不丢；复杂环境
/// （无法解析的 \begin…\end）降级为等宽文本。
/// </para>
/// </summary>
internal static class MathFormatter
{
    private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
    {
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε",
        ["varepsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ", ["iota"] = "ι",
        ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ", ["pi"] = "π",
        ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ", ["phi"] = "φ",
        ["varphi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
        ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Xi"] = "Ξ",
        ["Pi"] = "Π", ["Sigma"] = "Σ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
        ["times"] = "×", ["div"] = "÷", ["pm"] = "±", ["mp"] = "∓", ["cdot"] = "·",
        ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["iint"] = "∬", ["infty"] = "∞",
        ["lim"] = "lim", ["log"] = "log", ["ln"] = "ln", ["lg"] = "lg", ["exp"] = "exp",
        ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["cot"] = "cot", ["sec"] = "sec",
        ["csc"] = "csc", ["arcsin"] = "arcsin", ["arccos"] = "arccos", ["arctan"] = "arctan",
        ["sinh"] = "sinh", ["cosh"] = "cosh", ["tanh"] = "tanh", ["min"] = "min", ["max"] = "max",
        ["sup"] = "sup", ["inf"] = "inf", ["det"] = "det", ["gcd"] = "gcd", ["deg"] = "deg",
        ["mod"] = "mod", ["bmod"] = "mod",
        ["partial"] = "∂", ["nabla"] = "∇", ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥",
        ["geq"] = "≥", ["ne"] = "≠", ["neq"] = "≠", ["approx"] = "≈", ["equiv"] = "≡",
        ["sim"] = "∼", ["simeq"] = "≃", ["cong"] = "≅", ["propto"] = "∝", ["in"] = "∈",
        ["notin"] = "∉", ["ni"] = "∋", ["subset"] = "⊂", ["subseteq"] = "⊆", ["supset"] = "⊃",
        ["supseteq"] = "⊇", ["cup"] = "∪", ["cap"] = "∩", ["emptyset"] = "∅", ["varnothing"] = "∅",
        ["forall"] = "∀", ["exists"] = "∃", ["neg"] = "¬", ["land"] = "∧", ["lor"] = "∨",
        ["oplus"] = "⊕", ["otimes"] = "⊗", ["perp"] = "⊥", ["parallel"] = "∥", ["angle"] = "∠",
        ["triangle"] = "△", ["circ"] = "∘", ["degree"] = "°", ["prime"] = "′", ["therefore"] = "∴",
        ["because"] = "∵", ["ldots"] = "…", ["dots"] = "…", ["cdots"] = "⋯", ["vdots"] = "⋮",
        ["ddots"] = "⋱", ["hbar"] = "ℏ", ["ell"] = "ℓ", ["Re"] = "ℜ", ["Im"] = "ℑ",
        ["to"] = "→", ["gets"] = "←", ["rightarrow"] = "→", ["leftarrow"] = "←",
        ["leftrightarrow"] = "↔", ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐",
        ["Leftrightarrow"] = "⇔", ["implies"] = "⟹", ["impliedby"] = "⟸", ["iff"] = "⟺",
        ["mapsto"] = "↦", ["uparrow"] = "↑", ["downarrow"] = "↓",
        ["langle"] = "⟨", ["rangle"] = "⟩", ["lfloor"] = "⌊", ["rfloor"] = "⌋",
        ["lceil"] = "⌈", ["rceil"] = "⌉", ["lvert"] = "|", ["rvert"] = "|",
        ["lVert"] = "‖", ["rVert"] = "‖", ["vert"] = "|", ["Vert"] = "‖",
        ["quad"] = " ", ["qquad"] = "  ", [" " ] = " ", [":"] = " ", [">"] = " ", ["!"] = "",
    };

    public static Span Build(string latex, double fontSize, Brush foreground, FontFamily family)
    {
        var span = new Span();
        var parser = new Parser(latex ?? string.Empty, fontSize, foreground, family);
        parser.ParseInto(span);
        return span;
    }

    private sealed class Parser
    {
        private readonly string _text;
        private readonly double _size;
        private readonly Brush _fg;
        private readonly FontFamily _family;
        private int _i;

        internal Parser(string text, double size, Brush foreground, FontFamily family)
        {
            _text = text;
            _size = size;
            _fg = foreground;
            _family = family;
        }

        internal void ParseInto(Span target, char stop = '\0')
        {
            var literal = new StringBuilder();
            while (_i < _text.Length)
            {
                var c = _text[_i];
                if (stop != '\0' && c == stop)
                {
                    _i++;
                    break;
                }

                if (c == '\\')
                {
                    Flush(target, literal);
                    ParseCommand(target);
                    continue;
                }

                if (c == '^' || c == '_')
                {
                    Flush(target, literal);
                    ParseScript(target, c == '^');
                    continue;
                }

                if (c == '{')
                {
                    Flush(target, literal);
                    _i++;
                    var group = new Span();
                    ParseInto(group, '}');
                    target.Inlines.Add(group);
                    continue;
                }

                if (c == '}')
                {
                    _i++;
                    break;
                }

                literal.Append(c);
                _i++;
            }

            Flush(target, literal);
        }

        private static void Flush(Span target, StringBuilder literal)
        {
            if (literal.Length == 0)
            {
                return;
            }

            target.Inlines.Add(new Run(literal.ToString()));
            literal.Clear();
        }

        private void ParseCommand(Span target)
        {
            _i++; // '\'
            var start = _i;
            while (_i < _text.Length && char.IsLetter(_text[_i]))
            {
                _i++;
            }

            var name = _text[start.._i];
            if (name.Length == 0 && _i < _text.Length)
            {
                // \{ \} \| \, \; 这类单字符命令
                name = _text[_i].ToString();
                _i++;
            }

            if (TryParseSizedCommand(target, name)
                || TryParseDecorateCommand(target, name)
                || TryParseEnvironmentCommand(target, name))
            {
                return;
            }

            if (Symbols.TryGetValue(name, out var symbol))
            {
                target.Inlines.Add(new Run(symbol));
                return;
            }

            // 子集外命令：保留命令名，至少不把公式吃空。
            target.Inlines.Add(new Run("\\" + name));
        }

        /// <summary>分式、二项式、根式与字体样式命令。</summary>
        private bool TryParseSizedCommand(Span target, string name)
        {
            switch (name)
            {
                case "frac" or "dfrac" or "tfrac":
                    AddFraction(target);
                    return true;
                case "binom":
                    AddBinomial(target);
                    return true;
                case "sqrt":
                    AddRoot(target);
                    return true;
                case "text" or "textup" or "textrm" or "mathrm" or "mathbf" or "mathit"
                    or "mathsf" or "mathtt" or "mathbb" or "mathcal" or "operatorname":
                    AddStyledText(target, name);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>上划线 / 重音、空定界符与只影响排版风格、无可见文字的命令。</summary>
        private bool TryParseDecorateCommand(Span target, string name)
        {
            switch (name)
            {
                case "overline" or "bar" or "underline":
                    AddOverUnder(target, name == "underline");
                    return true;
                case "vec" or "hat" or "widehat" or "tilde" or "dot" or "ddot":
                    AddAccent(target, name);
                    return true;
                case "left" or "right":
                    // 定界符本身由后续字符输出；\left. / \right. 表示空定界符，要吞掉点号。
                    if (_i < _text.Length && _text[_i] == '.')
                    {
                        _i++;
                    }

                    return true;
                case "limits" or "nolimits" or "displaystyle" or "textstyle":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>矩阵 / 对齐环境、换行与转义花括号 / 双竖线。</summary>
        private bool TryParseEnvironmentCommand(Span target, string name)
        {
            switch (name)
            {
                case "begin":
                    AddEnvironment(target);
                    return true;
                case "\\":
                    target.Inlines.Add(new LineBreak());
                    return true;
                case "{":
                    target.Inlines.Add(new Run("{"));
                    return true;
                case "}":
                    target.Inlines.Add(new Run("}"));
                    return true;
                case "|":
                    target.Inlines.Add(new Run("‖"));
                    return true;
                default:
                    return false;
            }
        }

        private void ParseScript(Span target, bool superscript)
        {
            _i++; // ^ or _
            Span script;
            if (_i < _text.Length && _text[_i] == '{')
            {
                _i++;
                script = new Span();
                ParseInto(script, '}');
            }
            else if (_i < _text.Length)
            {
                script = new Span();
                script.Inlines.Add(new Run(_text[_i].ToString()));
                _i++;
            }
            else
            {
                return;
            }

            script.FontSize = _size * 0.72;
            script.BaselineAlignment = superscript ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;

            if (target.Inlines.LastInline is { } last)
            {
                target.Inlines.Remove(last);
                var group = new Span();
                group.Inlines.Add(last);
                group.Inlines.Add(script);
                target.Inlines.Add(group);
            }
            else
            {
                target.Inlines.Add(script);
            }
        }

        private void AddFraction(Span target)
        {
            var numerator = ReadGroupSpan();
            var denominator = ReadGroupSpan();
            var grid = new Grid { Margin = new Thickness(2, 0, 2, 0) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = MakeCell(numerator);
            var line = new Border { Height = 1, Background = _fg, Margin = new Thickness(1, 1, 1, 1) };
            var bottom = MakeCell(denominator);
            Grid.SetRow(top, 0);
            Grid.SetRow(line, 1);
            Grid.SetRow(bottom, 2);
            grid.Children.Add(top);
            grid.Children.Add(line);
            grid.Children.Add(bottom);

            target.Inlines.Add(new InlineUIContainer(grid) { BaselineAlignment = BaselineAlignment.Center });
        }

        private void AddBinomial(Span target)
        {
            var top = ReadGroupSpan();
            var bottom = ReadGroupSpan();
            var grid = new Grid { Margin = new Thickness(1, 0, 1, 0) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var topCell = MakeCell(top);
            var bottomCell = MakeCell(bottom);
            Grid.SetRow(topCell, 0);
            Grid.SetRow(bottomCell, 1);
            grid.Children.Add(topCell);
            grid.Children.Add(bottomCell);

            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(Stretch("("));
            panel.Children.Add(grid);
            panel.Children.Add(Stretch(")"));
            target.Inlines.Add(new InlineUIContainer(panel) { BaselineAlignment = BaselineAlignment.Center });
        }

        private void AddOverUnder(Span target, bool underline)
        {
            var content = ReadGroupSpan();
            var border = new Border
            {
                BorderBrush = _fg,
                BorderThickness = underline ? new Thickness(0, 0, 0, 1) : new Thickness(0, 1, 0, 0),
                Padding = new Thickness(1, 0, 1, 0),
                Child = MakeCell(content),
            };
            target.Inlines.Add(new InlineUIContainer(border) { BaselineAlignment = BaselineAlignment.Center });
        }

        private void AddAccent(Span target, string name)
        {
            var content = ReadGroupSpan();
            var accent = name switch
            {
                "vec" => "\u20D7",
                "hat" or "widehat" => "\u0302",
                "tilde" => "\u0303",
                "dot" => "\u0307",
                "ddot" => "\u0308",
                _ => string.Empty,
            };
            if (accent.Length > 0)
            {
                content.Inlines.Add(new Run(accent));
            }

            target.Inlines.Add(content);
        }

        private void AddRoot(Span target)
        {
            string? index = null;
            if (_i < _text.Length && _text[_i] == '[')
            {
                var end = _text.IndexOf(']', _i);
                if (end > _i)
                {
                    index = _text[(_i + 1)..end];
                    _i = end + 1;
                }
            }

            var content = ReadGroupSpan();
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(index))
            {
                var indexRun = new TextBlock
                {
                    Text = index,
                    FontSize = _size * 0.62,
                    Foreground = _fg,
                    FontFamily = _family,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 0, 1, 0),
                };
                panel.Children.Add(indexRun);
            }

            panel.Children.Add(new TextBlock
            {
                Text = "√",
                FontSize = _size * 1.05,
                Foreground = _fg,
                FontFamily = _family,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var body = new Border
            {
                BorderBrush = _fg,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(1, 1, 1, 0),
                Child = MakeCell(content),
            };
            panel.Children.Add(body);
            target.Inlines.Add(new InlineUIContainer(panel) { BaselineAlignment = BaselineAlignment.Center });
        }

        private void AddStyledText(Span target, string style)
        {
            var content = ReadRawGroup();
            var run = new Run(content);
            if (style == "mathbf")
            {
                run.FontWeight = FontWeights.Bold;
            }
            else if (style == "mathit")
            {
                run.FontStyle = FontStyles.Italic;
            }
            else if (style is "mathbb" or "mathcal")
            {
                run.FontFamily = new FontFamily("Cambria Math");
            }
            else if (style == "mathtt")
            {
                run.FontFamily = new FontFamily("Consolas");
            }

            target.Inlines.Add(run);
        }

        private void AddEnvironment(Span target)
        {
            // _i 指向 \begin 后的第一个字符；必须跳过左花括号，否则环境名会被读成 "{array"。
            if (_i >= _text.Length || _text[_i] != '{')
            {
                target.Inlines.Add(new Run("\\begin"));
                return;
            }

            var envStart = _i + 1;
            var close = _text.IndexOf('}', envStart);
            if (close < 0)
            {
                target.Inlines.Add(new Run("\\begin"));
                return;
            }

            var env = _text[envStart..close].Trim();
            _i = close + 1;
            if (env == "array" && _i < _text.Length && _text[_i] == '{')
            {
                // array 的列格式说明（如 {cc}）不是矩阵内容，跳过。
                var specClose = _text.IndexOf('}', _i);
                if (specClose > 0)
                {
                    _i = specClose + 1;
                }
            }

            var endMarker = "\\end{" + env + "}";
            var end = _text.IndexOf(endMarker, _i, StringComparison.Ordinal);
            if (end < 0)
            {
                target.Inlines.Add(new Run("\\begin{" + env + "}"));
                return;
            }

            var body = _text[_i..end];
            _i = end + endMarker.Length;
            var rows = SplitRows(body);
            var columnCount = rows.Count == 0 ? 1 : rows.Max(row => SplitCells(row).Count);
            target.Inlines.Add(new InlineUIContainer(BuildEnvironmentHost(env, rows, columnCount))
            {
                BaselineAlignment = BaselineAlignment.Center,
            });
        }

        private FrameworkElement BuildEnvironmentHost(string env, List<string> rows, int columnCount)
        {
            var grid = new Grid { Margin = new Thickness(2, 0, 2, 0) };
            for (var c = 0; c < columnCount; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            for (var r = 0; r < rows.Count; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cells = SplitCells(rows[r]);
                for (var c = 0; c < columnCount; c++)
                {
                    var cell = new TextBlock
                    {
                        Margin = new Thickness(4, 1, 4, 1),
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontFamily = _family,
                        FontSize = _size,
                        Foreground = _fg,
                    };
                    if (c < cells.Count)
                    {
                        var span = new Span();
                        new Parser(cells[c], _size, _fg, _family).ParseInto(span);
                        cell.Inlines.Add(span);
                    }

                    Grid.SetRow(cell, r);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }

            var left = env switch
            {
                "pmatrix" => "(", "bmatrix" => "[", "Bmatrix" => "{", "vmatrix" => "|",
                "Vmatrix" => "‖", "cases" => "{", _ => string.Empty,
            };
            var right = env switch
            {
                "pmatrix" => ")", "bmatrix" => "]", "Bmatrix" => "}", "vmatrix" => "|",
                "Vmatrix" => "‖", _ => string.Empty,
            };
            if (left.Length == 0 && right.Length == 0)
            {
                return grid;
            }

            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (left.Length > 0)
            {
                panel.Children.Add(Stretch(left));
            }

            panel.Children.Add(grid);
            if (right.Length > 0)
            {
                panel.Children.Add(Stretch(right));
            }

            return panel;
        }

        private TextBlock Stretch(string text) => new()
        {
            Text = text,
            FontSize = _size * 1.6,
            Foreground = _fg,
            FontFamily = _family,
            VerticalAlignment = VerticalAlignment.Center,
        };

        private TextBlock MakeCell(Span span)
        {
            var block = new TextBlock
            {
                TextAlignment = TextAlignment.Center,
                FontFamily = _family,
                FontSize = _size,
                Foreground = _fg,
            };
            block.Inlines.Add(span);
            return block;
        }

        private Span ReadGroupSpan()
        {
            var span = new Span();
            if (_i < _text.Length && _text[_i] == '{')
            {
                _i++;
                ParseInto(span, '}');
            }

            return span;
        }

        private string ReadRawGroup()
        {
            if (_i >= _text.Length || _text[_i] != '{')
            {
                return string.Empty;
            }

            var depth = 0;
            var start = ++_i;
            while (_i < _text.Length)
            {
                if (_text[_i] == '{')
                {
                    depth++;
                }
                else if (_text[_i] == '}')
                {
                    if (depth == 0)
                    {
                        var text = _text[start.._i];
                        _i++;
                        return text;
                    }

                    depth--;
                }

                _i++;
            }

            return _text[start..];
        }

        private static List<string> SplitRows(string body)
            => body.Split("\\\\", StringSplitOptions.None)
                .Select(row => row.Trim())
                .Where(row => row.Length > 0)
                .ToList();

        private static List<string> SplitCells(string row)
            => row.Split('&').Select(cell => cell.Trim()).ToList();
    }
}
