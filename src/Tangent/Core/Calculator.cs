using System.Windows;
using System.Windows.Media;
using Tangent.Engine;
using Tangent.Views;

namespace Tangent.Core;

/// <summary>A key on the on-screen keypad: its normal action, its 2nd action and its ALPHA letter.</summary>
public sealed record KeyDef(
    string Label,
    KeyAction? Primary,
    string? SecondLabel = null,
    KeyAction? Second = null,
    string? AlphaLabel = null,
    KeyKind Kind = KeyKind.Normal,
    string? Special = null);

public enum KeyKind { Normal, Number, Operator, Function, Top, Second, Alpha, Enter, Arrow }

/// <summary>The calculator: owns the state, routes keys to the current screen and draws everything.</summary>
public sealed class Calculator
{
    public AppState S { get; }
    public MathEnv Env { get; }
    public Settings Set => S.Settings;
    public Theme Theme => Set.DarkScreen ? Theme.Dark : Theme.Light;

    /// <summary>Bumped whenever something a graph depends on may have changed.</summary>
    public int Version { get; private set; }

    public bool Second { get; set; }
    public bool Alpha { get; set; }
    public bool AlphaLock { get; set; }
    public bool CursorOn { get; set; } = true;
    public double Fs { get; private set; } = 20;

    public View Current { get; private set; }
    public MenuView? Menu { get; set; }
    public ErrorOverlay? Error { get; set; }

    public HomeView Home { get; }
    public YEditorView YEditor { get; }
    public GraphView Graph { get; }
    public TableView Table { get; }
    public FieldsView WindowEditor { get; }
    public FieldsView TableSetup { get; }
    public OptionsView ModeScreen { get; }
    public OptionsView FormatScreen { get; }

    public event Action? Changed;

    public Calculator(AppState state)
    {
        S = state;
        S.EnsureDefaults();
        Env = new MathEnv(S.Vars) { YFunction = i => S.Y[i].Parsed };

        Home = new HomeView(this);
        YEditor = new YEditorView(this);
        Graph = new GraphView(this);
        Table = new TableView(this);
        WindowEditor = new FieldsView(this, "WINDOW", ["Xmin", "Xmax", "Xscl", "Ymin", "Ymax", "Yscl", "Xres"]);
        TableSetup = new FieldsView(this, "TABLE SETUP", ["TblStart", "ΔTbl"], () => Table.ResetPosition());

        ModeScreen = new OptionsView(this, "MODE",
        [
            new(["NORMAL", "SCI", "ENG"], () => (int)Set.Notation, i => Set.Notation = (Notation)i),
            new(["FLOAT", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9"], () => Set.Fix + 1, i => Set.Fix = i - 1),
            new(["RADIAN", "DEGREE"], () => Set.Degrees ? 1 : 0, i => Set.Degrees = i == 1),
            new(["CONNECTED", "DOT"], () => Set.DotMode ? 1 : 0, i => Set.DotMode = i == 1),
            new(["LIGHT SCREEN", "DARK SCREEN"], () => Set.DarkScreen ? 1 : 0, i => Set.DarkScreen = i == 1),
        ]);
        FormatScreen = new OptionsView(this, "FORMAT",
        [
            new(["AxesOn", "AxesOff"], () => Set.Axes ? 0 : 1, i => Set.Axes = i == 0),
            new(["GridOff", "GridDot", "GridLine"], () => Set.Grid, i => Set.Grid = i),
            new(["LabelOn", "LabelOff"], () => Set.Labels ? 0 : 1, i => Set.Labels = i == 0),
            new(["CoordOn", "CoordOff"], () => Set.Coords ? 0 : 1, i => Set.Coords = i == 0),
        ]);

        Current = Home;
        ApplySettings();
    }

    public void ApplySettings() => Env.Degrees = Set.Degrees;

    public void Touch() => Version++;

    public void Invalidate() => Changed?.Invoke();

    public double V(string name) => Env.Get(name);

    public void SetV(string name, double value)
    {
        Env.Set(name, value);
        Touch();
    }

    public string Fmt(double v) => NumberFormat.Format(v, Set.Notation, Set.Fix);

    public string FmtFit(double v, int maxChars) => NumberFormat.Fit(v, maxChars, Set.Notation, Set.Fix);

    public CursorKind CursorKind => Second ? CursorKind.Second : Alpha ? CursorKind.Alpha : CursorKind.Bar;

    public void Show(View v)
    {
        Menu = null;
        if (Current == v)
        {
            v.OnShow();
            return;
        }
        Current.OnHide();
        Current = v;
        v.OnShow();
    }

    public void ShowError(CalcError e, Action? onGoto = null, Action? onQuit = null) =>
        Error = new ErrorOverlay(this, e.Title, onGoto, onQuit);

    /// <summary>Menu picks paste into the current editor, or onto the home screen.</summary>
    public void InsertText(string text)
    {
        if (!Current.AcceptsText) Show(Home);
        Current.Insert(text);
    }

    /// <summary>An on-screen keypad press: resolves 2nd and ALPHA first.</summary>
    public void Press(KeyDef k)
    {
        if (k.Special == "2nd")
        {
            Second = !Second;
            Invalidate();
            return;
        }
        if (k.Special == "alpha")
        {
            if (Second) { Second = false; Alpha = AlphaLock = true; }
            else if (Alpha) Alpha = AlphaLock = false;
            else Alpha = true;
            Invalidate();
            return;
        }

        KeyAction? action;
        if (Second) action = k.Second ?? k.Primary;
        else if (Alpha && k.AlphaLabel is { } letter)
            action = KeyAction.Txt(letter == "␣" ? " " : letter);
        else action = k.Primary;

        Second = false;
        if (!AlphaLock) Alpha = false;
        if (action is { } a) Do(a);
        else Invalidate();
    }

    /// <summary>Runs one action: error box, then open menu, then the current screen, then global keys.</summary>
    public void Do(KeyAction a)
    {
        CursorOn = true;
        if (Error is not null)
        {
            Error.Handle(a);
            Invalidate();
            return;
        }
        if (Menu is not null)
        {
            var m = Menu;
            if (m.Handle(a))
            {
                Invalidate();
                return;
            }
            Menu = null;
        }
        if (!Current.Handle(a)) Global(a);
        Invalidate();
    }

    private void Global(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.YEdit: Show(YEditor); break;
            case Cmd.Window: Show(WindowEditor); break;
            case Cmd.Graph: Show(Graph); break;
            case Cmd.Trace: Show(Graph); Graph.BeginTrace(); break;
            case Cmd.Table: Show(Table); break;
            case Cmd.TblSet: Show(TableSetup); break;
            case Cmd.Format: Show(FormatScreen); break;
            case Cmd.Mode: Show(ModeScreen); break;
            case Cmd.Zoom: Menu = Menus.Zoom(this); break;
            case Cmd.CalcMenu: Menu = Menus.Calc(this); break;
            case Cmd.Math: Menu = Menus.Math(this); break;
            case Cmd.Test: Menu = Menus.Test(this); break;
            case Cmd.Vars: Menu = Menus.Vars(this); break;
            case Cmd.Catalog: Menu = Menus.Catalog(this); break;
            case Cmd.Quit: Show(Home); break;
            case Cmd.Clear: Show(Home); break;
            case Cmd.Entry:
                Show(Home);
                Home.RecallEntry();
                break;
            case Cmd.Text:
                Show(Home);
                Home.Handle(a);
                break;
        }
    }

    // ------------------------------------------------------------------ drawing

    public void Render(DrawingContext dc, Size size, double dpi)
    {
        Fs = Math.Clamp(Math.Min(size.Height / 15.5, size.Width / 26), 12, 30);
        var g = new Gfx(dc, Theme, dpi, Math.Round(Fs));
        var full = new Rect(size);
        g.Fill(full, g.T.ScreenBg);

        double sh = Math.Round(g.Fs * 1.45);
        var status = new Rect(0, 0, size.Width, sh);
        DrawStatus(g, status);

        var content = new Rect(0, sh, size.Width, Math.Max(0, size.Height - sh));
        dc.PushClip(new RectangleGeometry(content));
        if (Error is not null) Error.Render(g, content);
        else if (Menu is not null) Menu.Render(g, content);
        else Current.Render(g, content);
        dc.Pop();
    }

    private void DrawStatus(Gfx g, Rect r)
    {
        g.Fill(r, g.T.StatusBg);
        double fs = g.Fs * 0.68;
        double x = r.Left + g.Fs * 0.6;
        double y = r.Top + (r.Height - fs * 1.33) / 2;

        string[] parts =
        [
            Set.Degrees ? "DEGREE" : "RADIAN",
            Set.Fix < 0 ? "FLOAT" : "FIX " + Set.Fix,
            Set.Notation == Notation.Normal ? "" : Set.Notation.ToString().ToUpperInvariant(),
            "REAL",
        ];
        foreach (var p in parts.Where(p => p.Length > 0))
            x += g.Text(p, x, y, g.T.StatusText, fs, mono: false, bold: true) + fs * 1.1;

        string title = Error is not null ? "ERROR" : Menu is not null ? "MENU" : Current.Title;
        if (title.Length > 0)
        {
            var ft = g.Make(title, g.T.Accent, fs, mono: false, bold: true);
            g.Dc.DrawText(ft, new Point(Math.Max(x, (r.Width - ft.Width) / 2), y));
        }

        string? badge = Second ? "2ND" : AlphaLock ? "A-LOCK" : Alpha ? "ALPHA" : null;
        if (badge is not null)
        {
            var ft = g.Make(badge, g.T.SelText, fs, mono: false, bold: true);
            var box = new Rect(r.Right - ft.Width - g.Fs * 1.2, r.Top + 4, ft.Width + 12, r.Height - 8);
            g.RoundRect(box, Second ? g.T.Accent : g.T.FuncBrush(2), null, 4);
            g.Dc.DrawText(ft, new Point(box.Left + 6, box.Top + (box.Height - ft.Height) / 2));
        }
    }
}
