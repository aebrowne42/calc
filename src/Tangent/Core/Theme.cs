using System.Windows.Media;

namespace Tangent.Core;

public sealed class Theme
{
    public required Brush ScreenBg { get; init; }
    public required Brush Text { get; init; }
    public required Brush Dim { get; init; }
    public required Brush Accent { get; init; }
    public required Brush SelBg { get; init; }
    public required Brush SelText { get; init; }
    public required Brush Axis { get; init; }
    public required Brush Grid { get; init; }
    public required Brush GridMajor { get; init; }
    public required Brush Error { get; init; }
    public required Brush StatusBg { get; init; }
    public required Brush StatusText { get; init; }
    public required Brush Panel { get; init; }
    public required Brush PanelBorder { get; init; }
    public required Color[] Func { get; init; }

    public Brush FuncBrush(int i) => Brushes[i];
    private Brush[]? _brushes;
    private Brush[] Brushes => _brushes ??= [.. Func.Select(c => Freeze(new SolidColorBrush(c)))];

    public static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }

    private static Brush B(string hex) => Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly Theme Light = new()
    {
        ScreenBg = B("#FCFCFD"),
        Text = B("#1B1C21"),
        Dim = B("#6B7080"),
        Accent = B("#0067C0"),
        SelBg = B("#0067C0"),
        SelText = B("#FFFFFF"),
        Axis = B("#3A3D45"),
        Grid = B("#E3E6EC"),
        GridMajor = B("#C9CDD6"),
        Error = B("#C42B1C"),
        StatusBg = B("#EEF0F4"),
        StatusText = B("#4A4F5C"),
        Panel = B("#EBFFFFFF"),
        PanelBorder = B("#D0D4DC"),
        Func =
        [
            C("#1E66F5"), C("#D20F39"), C("#40A02B"), C("#8839EF"), C("#FE640B"),
            C("#179299"), C("#D946A8"), C("#8B5A2B"), C("#04A5E5"), C("#C98A12"),
        ],
    };

    public static readonly Theme Dark = new()
    {
        ScreenBg = B("#14161B"),
        Text = B("#ECEEF3"),
        Dim = B("#8F96A5"),
        Accent = B("#4CC2FF"),
        SelBg = B("#4CC2FF"),
        SelText = B("#0B0C0F"),
        Axis = B("#C5CAD4"),
        Grid = B("#232730"),
        GridMajor = B("#343A46"),
        Error = B("#FF99A4"),
        StatusBg = B("#1C1F26"),
        StatusText = B("#A9B0BE"),
        Panel = B("#EB1C1F26"),
        PanelBorder = B("#3A404C"),
        Func =
        [
            C("#89B4FA"), C("#F38BA8"), C("#A6E3A1"), C("#CBA6F7"), C("#FAB387"),
            C("#94E2D5"), C("#F5C2E7"), C("#D9A066"), C("#89DCEB"), C("#F9E2AF"),
        ],
    };
}
