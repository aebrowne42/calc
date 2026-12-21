using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Tangent.Core;
using static Tangent.Core.KeyAction;

namespace Tangent.UI;

/// <summary>
/// The on-screen keypad. The layout follows the classic graphing-calculator arrangement
/// (Y= WINDOW ZOOM TRACE GRAPH on top, 2nd/ALPHA shift keys, arrows on the right), with calculus shortcuts added.
/// </summary>
public sealed class Keypad : Grid
{
    private readonly Calculator _calc;
    private readonly Dictionary<string, Border> _special = [];
    private readonly DispatcherTimer _repeat = new();
    private KeyDef? _repeating;

    private static readonly Color ChromeBg = Rgb("#1C1D21");
    private static readonly Color SecondColor = Rgb("#6CB8FF");
    private static readonly Color AlphaColor = Rgb("#7FD49B");

    public static Color Rgb(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static KeyDef K(string label, KeyAction? primary, string? second = null, KeyAction? secondAction = null,
        string? alpha = null, KeyKind kind = KeyKind.Normal, string? special = null) =>
        new(label, primary, second, secondAction, alpha, kind, special);

    // 5 columns × 10 rows; null = cell used by the arrow pad.
    private static readonly KeyDef?[][] Layout =
    [
        [
            K("Y=", Cmd.YEdit, kind: KeyKind.Top),
            K("WINDOW", Cmd.Window, "TBLSET", Cmd.TblSet, kind: KeyKind.Top),
            K("ZOOM", Cmd.Zoom, "FORMAT", Cmd.Format, kind: KeyKind.Top),
            K("TRACE", Cmd.Trace, "CALC", Cmd.CalcMenu, kind: KeyKind.Top),
            K("GRAPH", Cmd.Graph, "TABLE", Cmd.Table, kind: KeyKind.Top),
        ],
        [
            K("2nd", null, kind: KeyKind.Second, special: "2nd"),
            K("MODE", Cmd.Mode, "QUIT", Cmd.Quit, kind: KeyKind.Function),
            K("DEL", Cmd.Del, "INS", Cmd.Ins, kind: KeyKind.Function),
            null, null,
        ],
        [
            K("ALPHA", null, "A-LOCK", null, kind: KeyKind.Alpha, special: "alpha"),
            K("X,T,θ,n", Txt("X"), kind: KeyKind.Function),
            K("d/dx", Txt("nDeriv("), "Σ(", Txt("Σ("), kind: KeyKind.Function),
            null, null,
        ],
        [
            K("MATH", Cmd.Math, "TEST", Cmd.Test, "A", KeyKind.Function),
            K("∫dx", Txt("fnInt("), "solve(", Txt("solve("), "B", KeyKind.Function),
            K("ANS", Txt("Ans"), "►Frac", Txt("►Frac"), "C", KeyKind.Function),
            K("VARS", Cmd.Vars, "CATALOG", Cmd.Catalog, kind: KeyKind.Function),
            K("CLEAR", Cmd.Clear, kind: KeyKind.Function),
        ],
        [
            K("x⁻¹", Txt("⁻¹"), alpha: "D"),
            K("SIN", Txt("sin("), "sin⁻¹", Txt("sin⁻¹("), "E"),
            K("COS", Txt("cos("), "cos⁻¹", Txt("cos⁻¹("), "F"),
            K("TAN", Txt("tan("), "tan⁻¹", Txt("tan⁻¹("), "G"),
            K("^", Txt("^"), "π", Txt("π"), "H", KeyKind.Operator),
        ],
        [
            K("x²", Txt("²"), "√", Txt("√("), "I"),
            K(",", Txt(","), "ᴇᴇ", Txt("ᴇ"), "J"),
            K("(", Txt("("), alpha: "K"),
            K(")", Txt(")"), alpha: "L"),
            K("÷", Txt("/"), "e", Txt("e"), "M", KeyKind.Operator),
        ],
        [
            K("LOG", Txt("log("), "10ˣ", Txt("10^("), "N"),
            K("7", Txt("7"), alpha: "O", kind: KeyKind.Number),
            K("8", Txt("8"), alpha: "P", kind: KeyKind.Number),
            K("9", Txt("9"), alpha: "Q", kind: KeyKind.Number),
            K("×", Txt("*"), alpha: "R", kind: KeyKind.Operator),
        ],
        [
            K("LN", Txt("ln("), "eˣ", Txt("e^("), "S"),
            K("4", Txt("4"), alpha: "T", kind: KeyKind.Number),
            K("5", Txt("5"), alpha: "U", kind: KeyKind.Number),
            K("6", Txt("6"), alpha: "V", kind: KeyKind.Number),
            K("−", Txt("-", autoAns: true), alpha: "W", kind: KeyKind.Operator),
        ],
        [
            K("STO→", Txt("→"), alpha: "X"),
            K("1", Txt("1"), alpha: "Y", kind: KeyKind.Number),
            K("2", Txt("2"), alpha: "Z", kind: KeyKind.Number),
            K("3", Txt("3"), alpha: "θ", kind: KeyKind.Number),
            K("+", Txt("+"), kind: KeyKind.Operator),
        ],
        [
            K("CATALOG", Cmd.Catalog, kind: KeyKind.Function),
            K("0", Txt("0"), "CATALOG", Cmd.Catalog, "␣", KeyKind.Number),
            K(".", Txt("."), kind: KeyKind.Number),
            K("(−)", Txt("-"), "ANS", Txt("Ans"), kind: KeyKind.Number),
            K("ENTER", Cmd.Enter, "ENTRY", Cmd.Entry, kind: KeyKind.Enter),
        ],
    ];

    public Keypad(Calculator calc)
    {
        _calc = calc;
        Margin = new Thickness(4, 14, 16, 10);
        for (int c = 0; c < 5; c++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < Layout.Length; r++)
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(r == 0 ? 1.05 : 1, GridUnitType.Star) });

        for (int r = 0; r < Layout.Length; r++)
            for (int c = 0; c < 5; c++)
                if (Layout[r][c] is { } def)
                {
                    var key = MakeKey(def);
                    SetRow(key, r);
                    SetColumn(key, c);
                    Children.Add(key);
                }

        var arrows = MakeArrowPad();
        SetRow(arrows, 1);
        SetColumn(arrows, 3);
        SetRowSpan(arrows, 2);
        SetColumnSpan(arrows, 2);
        Children.Add(arrows);

        _repeat.Tick += (_, _) =>
        {
            _repeat.Interval = TimeSpan.FromMilliseconds(55);
            if (_repeating is { } k) _calc.Press(k);
        };
        _calc.Changed += Refresh;
    }

    private void Refresh()
    {
        if (_special.TryGetValue("2nd", out var s))
            s.BorderBrush = _calc.Second ? Brushes.White : Brushes.Transparent;
        if (_special.TryGetValue("alpha", out var a))
            a.BorderBrush = _calc.Alpha ? Brushes.White : Brushes.Transparent;
    }

    private static (Color Bg, Color Fg) Colors(KeyKind kind) => kind switch
    {
        KeyKind.Top => (Rgb("#2C3442"), Rgb("#E8EEF8")),
        KeyKind.Second => (SecondColor, Rgb("#0B1A2A")),
        KeyKind.Alpha => (AlphaColor, Rgb("#0D2216")),
        KeyKind.Enter => (Rgb("#2F6FD6"), Colors2.White),
        KeyKind.Number => (Rgb("#3A3B41"), Colors2.White),
        KeyKind.Operator => (Rgb("#32353D"), Rgb("#F2F4F8")),
        KeyKind.Arrow => (Rgb("#2E3036"), Rgb("#E8EAEE")),
        _ => (Rgb("#2A2B30"), Rgb("#E8EAEE")),
    };

    private static class Colors2
    {
        public static readonly Color White = System.Windows.Media.Colors.White;
    }

    private Border MakeKey(KeyDef def)
    {
        var (bg, fg) = Colors(def.Kind);
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(15) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        if (def.SecondLabel is { } sl)
            grid.Children.Add(new TextBlock
            {
                Text = sl, FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(SecondColor),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Bottom,
            });
        if (def.AlphaLabel is { } al)
        {
            var t = new TextBlock
            {
                Text = al, FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(AlphaColor),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            };
            grid.Children.Add(t);
        }

        var face = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Brushes.Transparent,
            Child = new TextBlock
            {
                Text = def.Label,
                Foreground = new SolidColorBrush(fg),
                FontSize = def.Label.Length > 5 ? 11.5 : def.Label.Length > 3 ? 12.5 : 15.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.None,
            },
            SnapsToDevicePixels = true,
        };
        SetRow(face, 1);
        grid.Children.Add(face);

        var outer = new Border { Child = grid, Margin = new Thickness(4, 1, 4, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        if (def.Special is { } sp) _special[sp] = face;
        Wire(outer, face, def, bg);
        return outer;
    }

    private Border MakeArrowPad()
    {
        var pad = new Grid { Margin = new Thickness(8, 4, 8, 4) };
        for (int i = 0; i < 3; i++)
        {
            pad.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pad.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        void Add(string glyph, Cmd cmd, int r, int c)
        {
            var (bg, fg) = Colors(KeyKind.Arrow);
            var face = new Border
            {
                Background = new SolidColorBrush(bg),
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(2),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = glyph, Foreground = new SolidColorBrush(fg), FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Grid.SetRow(face, r);
            Grid.SetColumn(face, c);
            pad.Children.Add(face);
            Wire(face, face, K(glyph, cmd, kind: KeyKind.Arrow), bg, repeat: true);
        }
        Add("▲", Cmd.Up, 0, 1);
        Add("◀", Cmd.Left, 1, 0);
        Add("▶", Cmd.Right, 1, 2);
        Add("▼", Cmd.Down, 2, 1);
        return new Border { Child = pad };
    }

    private void Wire(Border hit, Border face, KeyDef def, Color bg, bool repeat = false)
    {
        repeat |= def.Label == "DEL";
        var normal = new SolidColorBrush(bg);
        var hover = new SolidColorBrush(Shade(bg, 1.18));
        var down = new SolidColorBrush(Shade(bg, 0.8));

        hit.MouseEnter += (_, _) => face.Background = hover;
        hit.MouseLeave += (_, _) =>
        {
            face.Background = normal;
            StopRepeat();
        };
        hit.MouseLeftButtonDown += (_, e) =>
        {
            face.Background = down;
            _calc.Press(def);
            if (repeat)
            {
                _repeating = def;
                _repeat.Interval = TimeSpan.FromMilliseconds(380);
                _repeat.Start();
            }
            e.Handled = true;
        };
        hit.MouseLeftButtonUp += (_, _) =>
        {
            face.Background = hover;
            StopRepeat();
        };
    }

    private void StopRepeat()
    {
        _repeat.Stop();
        _repeating = null;
    }

    private static Color Shade(Color c, double f) => Color.FromRgb(
        (byte)Math.Clamp(c.R * f + (f > 1 ? 8 : 0), 0, 255),
        (byte)Math.Clamp(c.G * f + (f > 1 ? 8 : 0), 0, 255),
        (byte)Math.Clamp(c.B * f + (f > 1 ? 8 : 0), 0, 255));

    public static Brush ChromeBrush => new SolidColorBrush(ChromeBg);
}
