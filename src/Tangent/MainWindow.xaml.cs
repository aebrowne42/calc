using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Tangent.Core;
using Tangent.UI;

namespace Tangent;

public partial class MainWindow : Window
{
    private readonly Calculator _calc;
    private readonly ScreenControl _screen;
    private readonly Keypad _keypad;
    private readonly DispatcherTimer _blink;
    private readonly string _statePath;
    private readonly bool _persist;

    public MainWindow()
    {
        InitializeComponent();
        var opts = App.Options;
        _statePath = AppState.DefaultPath;
        _persist = !opts.Fresh && opts.Shot is null;
        var state = _persist ? AppState.Load(_statePath) : new AppState();

        _calc = new Calculator(state);
        _screen = new ScreenControl(_calc);
        ScreenHost.Child = _screen;

        _keypad = new Keypad(_calc);
        Grid.SetColumn(_keypad, 1);
        Grid.SetRow(_keypad, 0);
        Root.Children.Add(_keypad);

        _calc.Changed += () => _screen.InvalidateVisual();

        _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _blink.Tick += (_, _) =>
        {
            _calc.CursorOn = !_calc.CursorOn;
            _screen.InvalidateVisual();
        };
        _blink.Start();

        PreviewKeyDown += OnKeyDown;
        PreviewTextInput += OnTextInput;
        Loaded += (_, _) => Keyboard.Focus(this);
        Closing += (_, _) => SaveState();
        Application.Current.SessionEnding += (_, _) => SaveState();

        if (opts.Width > 0) { Width = opts.Width; Height = opts.Height; }
        if (opts.Shot is not null)
        {
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -10000;
            Top = 0;
            ContentRendered += (_, _) => RunScriptAndShoot(opts);
        }
    }

    private void SaveState()
    {
        if (!_persist) return;
        try { _calc.S.Save(_statePath); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Dark title bar to match the app.
        var hwnd = new WindowInteropHelper(this).Handle;
        int on = 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // ------------------------------------------------------------------ keyboard

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        KeyAction? a = null;

        if (ctrl)
        {
            switch (key)
            {
                case Key.Q: a = Cmd.Quit; break;
                case Key.K: ToggleKeypad(); e.Handled = true; return;
                case Key.V: Paste(); e.Handled = true; return;
                case Key.C: CopyAnswer(); e.Handled = true; return;
                case Key.L: a = Cmd.Catalog; break;
                case Key.T: a = Cmd.Test; break;
            }
        }
        else
        {
            a = key switch
            {
                Key.Up => Cmd.Up,
                Key.Down => Cmd.Down,
                Key.Left => Cmd.Left,
                Key.Right => Cmd.Right,
                Key.Enter when mods.HasFlag(ModifierKeys.Shift) => Cmd.Entry,
                Key.Enter => Cmd.Enter,
                Key.Escape => Cmd.Clear,
                Key.Back => Cmd.Backspace,
                Key.Delete => Cmd.Del,
                Key.Insert => Cmd.Ins,
                Key.Home => Cmd.Home,
                Key.End => Cmd.End,
                Key.F1 => Cmd.YEdit,
                Key.F2 => Cmd.Window,
                Key.F3 => Cmd.Zoom,
                Key.F4 => Cmd.Trace,
                Key.F5 => Cmd.Graph,
                Key.F6 => Cmd.Table,
                Key.F7 => Cmd.CalcMenu,
                Key.F8 => Cmd.Mode,
                Key.F9 => Cmd.Math,
                Key.F11 => Cmd.Format,
                Key.F12 => Cmd.TblSet,
                _ => null,
            };
        }

        if (a is { } action)
        {
            _calc.Do(action);
            e.Handled = true;
        }
    }

    private void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        foreach (char ch in e.Text)
        {
            if (char.IsControl(ch)) continue;
            _calc.Do(KeyAction.Txt(ch.ToString()));
        }
        e.Handled = true;
    }

    private void Paste()
    {
        if (!Clipboard.ContainsText()) return;
        string text = Clipboard.GetText().ReplaceLineEndings(" ").Trim();
        foreach (var t in LineEditor.Split(text)) _calc.Do(KeyAction.Txt(t));
    }

    private void CopyAnswer()
    {
        var h = _calc.S.History;
        if (h.Count > 0) Clipboard.SetText(h[^1].Result.Replace("ᴇ", "E"));
    }

    private void ToggleKeypad()
    {
        bool hide = _keypad.Visibility == Visibility.Visible;
        _keypad.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        KeypadColumn.Width = hide ? new GridLength(0) : new GridLength(400);
    }

    // ------------------------------------------------------------------ scripted screenshots (for docs and testing)

    private void RunScriptAndShoot(AppOptions opts)
    {
        foreach (var a in ScriptParser.Parse(opts.Keys ?? "")) _calc.Do(a);
        _calc.CursorOn = true;
        _blink.Stop();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(this);
            var target = opts.ScreenOnly ? (FrameworkElement)ScreenFrame : Root;
            var bmp = new RenderTargetBitmap(
                (int)Math.Ceiling(target.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(target.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            if (opts.ScreenOnly)
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(target) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                        null, new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                bmp.Render(visual);
            }
            else bmp.Render(target);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(opts.Shot!)) enc.Save(fs);
            Close();
        });
    }
}

/// <summary>"{Y=}X^2{GRAPH}" → actions. Braces name a key; anything else is typed.</summary>
public static class ScriptParser
{
    public static IEnumerable<KeyAction> Parse(string script)
    {
        int i = 0;
        while (i < script.Length)
        {
            if (script[i] == '{')
            {
                int end = script.IndexOf('}', i);
                string name = script[(i + 1)..end].ToUpperInvariant();
                i = end + 1;
                yield return name switch
                {
                    "Y=" => Cmd.YEdit, "WINDOW" => Cmd.Window, "ZOOM" => Cmd.Zoom, "TRACE" => Cmd.Trace, "GRAPH" => Cmd.Graph,
                    "TBLSET" => Cmd.TblSet, "FORMAT" => Cmd.Format, "CALC" => Cmd.CalcMenu, "TABLE" => Cmd.Table,
                    "MODE" => Cmd.Mode, "QUIT" => Cmd.Quit, "MATH" => Cmd.Math, "TEST" => Cmd.Test, "VARS" => Cmd.Vars,
                    "CATALOG" => Cmd.Catalog, "ENTRY" => Cmd.Entry, "ENTER" => Cmd.Enter, "CLEAR" => Cmd.Clear,
                    "DEL" => Cmd.Del, "UP" => Cmd.Up, "DOWN" => Cmd.Down, "LEFT" => Cmd.Left, "RIGHT" => Cmd.Right,
                    "SUB" => KeyAction.Txt("-", autoAns: true),
                    _ => KeyAction.Txt(name),
                };
                continue;
            }
            yield return KeyAction.Txt(script[i].ToString());
            i++;
        }
    }
}
