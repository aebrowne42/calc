using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Tangent.Core;
using Tangent.Engine;

namespace Tangent.Views;

public enum CalcKind { Value, Zero, Minimum, Maximum, Intersect, Derivative, Integral, Tangent, Inflection }

/// <summary>
/// The graph screen: adaptive plotting (smooth curves, no false lines across asymptotes),
/// free cursor, TRACE, the CALC tools, the ZOOM tools, and mouse pan / wheel zoom / box zoom.
/// </summary>
public sealed class GraphView(Calculator c) : View(c)
{
    private enum Mode { Plain, Free, Trace, Calc, ZoomPick, Box }

    private sealed record Shade(int Fi, double A, double B);
    private sealed record Tangent(int Fi, double X0, double Y0, double M);
    private sealed record Mark(double X, double Y, int Fi);
    private sealed class Plot
    {
        public int Fi;
        public LineStyle Style;
        public Geometry? Line;
        public Geometry? Fill;
        public List<Point>? Dots;
    }

    private const int TraceSteps = 264;   // cursor steps across the screen, as on a TI-84 CE (ZDecimal → ΔX = 0.05)

    private Mode _mode = Mode.Plain;
    private CalcKind _kind;
    private int _step;
    private double _cx, _cy;
    private int _fi = -1;
    private double _left, _right;
    private int _curve1;
    private string? _input;
    private string? _label;
    private string? _extra;
    private Tangent? _liveTangent;
    private double _zoomFactor = 2;
    private (double X, double Y)? _boxStart;

    private readonly List<Shade> _shades = [];
    private readonly List<Tangent> _tangents = [];
    private readonly List<Mark> _marks = [];

    private Rect _r = new(0, 0, 792, 492);
    private string? _cacheKey;
    private List<Plot> _plots = [];
    private double[]? _prevWindow;

    // mouse
    private Point? _dragStart;
    private double[]? _dragWindow;
    private bool _dragging;
    private Point? _boxPx1, _boxPx2;

    public override string Title => _mode switch
    {
        Mode.Trace => "TRACE",
        Mode.Calc => "CALC",
        Mode.ZoomPick or Mode.Box => "ZOOM",
        _ => "GRAPH",
    };

    // ------------------------------------------------------------------ window helpers

    private double Xmin => C.V("Xmin");
    private double Xmax => C.V("Xmax");
    private double Ymin => C.V("Ymin");
    private double Ymax => C.V("Ymax");
    private bool WindowOk => Xmin < Xmax && Ymin < Ymax && double.IsFinite(Xmax - Xmin) && double.IsFinite(Ymax - Ymin);

    private double StepX => (Xmax - Xmin) / TraceSteps;
    private int StepsY => Math.Max(40, (int)Math.Round(TraceSteps * _r.Height / Math.Max(1, _r.Width)));
    private double StepY => (Ymax - Ymin) / StepsY;

    private double PX(double x) => _r.Left + (x - Xmin) / (Xmax - Xmin) * _r.Width;
    private double PY(double y) => _r.Bottom - (y - Ymin) / (Ymax - Ymin) * _r.Height;
    private double MX(double px) => Xmin + (px - _r.Left) / _r.Width * (Xmax - Xmin);
    private double MY(double py) => Ymin + (_r.Bottom - py) / _r.Height * (Ymax - Ymin);

    private double[] Window => [C.V("Xmin"), C.V("Xmax"), C.V("Xscl"), C.V("Ymin"), C.V("Ymax"), C.V("Yscl")];

    private void SetWindow(double xmin, double xmax, double ymin, double ymax, double? xscl = null, double? yscl = null, bool remember = true)
    {
        if (!(xmin < xmax && ymin < ymax) || !double.IsFinite(xmax - xmin) || !double.IsFinite(ymax - ymin)) return;
        if (xmax - xmin < 1e-10 * Math.Max(1, Math.Abs(xmin)) || ymax - ymin < 1e-10 * Math.Max(1, Math.Abs(ymin))) return;
        if (remember) _prevWindow = Window;
        var e = C.Env;
        e.Set("Xmin", xmin); e.Set("Xmax", xmax); e.Set("Ymin", ymin); e.Set("Ymax", ymax);
        if (xscl is { } xs) e.Set("Xscl", xs);
        if (yscl is { } ys) e.Set("Yscl", ys);
    }

    private void ApplyWindow(double[] w, bool remember = true) => SetWindow(w[0], w[1], w[3], w[4], w[2], w[5], remember);

    private List<int> Active()
    {
        var res = new List<int>();
        for (int i = 0; i < 10; i++)
            if (C.S.Y[i].Enabled && C.S.Y[i].Parsed is not null) res.Add(i);
        return res;
    }

    private Func<double, double> F(int i) =>
        C.S.Y[i].Parsed is { } n ? C.Env.Compile(n) : _ => double.NaN;

    private double Eval(int i, double x) => i < 0 ? double.NaN : F(i)(x);

    private double SnapX(double x) => Xmin + Math.Round((x - Xmin) / StepX) * StepX;

    private double Clean(double v, double scale) => Math.Abs(v) < 1e-9 * scale ? 0 : v;

    // ------------------------------------------------------------------ entry points

    public override void OnShow()
    {
        if (_mode == Mode.Free) _mode = Mode.Plain;
    }

    public void Reset()
    {
        _mode = Mode.Plain;
        _input = _label = _extra = null;
        _liveTangent = null;
        _shades.Clear();
        _tangents.Clear();
        _marks.Clear();
        _boxStart = null;
    }

    public void BeginTrace()
    {
        var act = Active();
        bool continuing = _mode is Mode.Trace or Mode.Calc && _cx >= Xmin && _cx <= Xmax;
        _input = _label = _extra = null;
        _liveTangent = null;
        if (act.Count == 0)
        {
            _mode = Mode.Free;
            _fi = -1;
            _cx = SnapX((Xmin + Xmax) / 2);
            _cy = (Ymin + Ymax) / 2;
            _label = "No functions are turned on in Y=";
            return;
        }
        if (!act.Contains(_fi)) _fi = act[0];
        if (!continuing) _cx = SnapX((Xmin + Xmax) / 2);
        _mode = Mode.Trace;
        _cy = Eval(_fi, _cx);
    }

    public void BeginCalc(CalcKind kind)
    {
        var act = Active();
        if (act.Count == 0 || (kind == CalcKind.Intersect && act.Count < 2))
        {
            Reset();
            _label = act.Count == 0 ? "No functions are turned on in Y=" : "Intersect needs two functions turned on";
            return;
        }
        bool onCurve = _mode is Mode.Trace or Mode.Calc && _cx >= Xmin && _cx <= Xmax;
        _shades.Clear();
        _tangents.Clear();
        _marks.Clear();
        _kind = kind;
        _step = 0;
        _mode = Mode.Calc;
        _label = _extra = _input = null;
        _liveTangent = null;
        if (!act.Contains(_fi)) _fi = act[0];
        if (!onCurve) _cx = SnapX((Xmin + Xmax) / 2);
        _cy = Eval(_fi, _cx);
        if (kind == CalcKind.Value) _input = "";
        if (kind is CalcKind.Derivative or CalcKind.Tangent) UpdateDerivative();
    }

    public void BeginZoomPick(double factor)
    {
        _mode = Mode.ZoomPick;
        _zoomFactor = factor;
        _cx = SnapX((Xmin + Xmax) / 2);
        _cy = (Ymin + Ymax) / 2;
        _label = null;
    }

    public void BeginBox()
    {
        _mode = Mode.Box;
        _boxStart = null;
        _cx = SnapX((Xmin + Xmax) / 2);
        _cy = (Ymin + Ymax) / 2;
        _label = null;
    }

    public void Zoom(string name)
    {
        double xc = (Xmin + Xmax) / 2, yc = (Ymin + Ymax) / 2;
        double aspect = _r.Height / Math.Max(1, _r.Width);
        switch (name)
        {
            case "ZStandard": SetWindow(-10, 10, -10, 10, 1, 1); break;
            case "ZDecimal":
            {
                double yh = Math.Round(6.6 * aspect / 0.05) * 0.05;
                SetWindow(-6.6, 6.6, -yh, yh, 1, 1);
                break;
            }
            case "ZTrig": SetWindow(-2.75 * Math.PI, 2.75 * Math.PI, -4, 4, Math.PI / 2, 1); break;   // ΔX = π/48: trace lands on π/2, π…
            case "ZInteger":
            {
                double cx = Math.Round(xc), cy = Math.Round(yc);
                SetWindow(cx - TraceSteps / 2, cx + TraceSteps / 2, cy - StepsY / 2, cy + StepsY / 2, 10, 10);
                break;
            }
            case "ZSquare":
            {
                double perPx = (Ymax - Ymin) / _r.Height;
                double half = perPx * _r.Width / 2;
                SetWindow(xc - half, xc + half, Ymin, Ymax);
                break;
            }
            case "ZoomFit": ZoomFit(); break;
            case "ZPrevious":
                if (_prevWindow is { } p) ApplyWindow(p);
                break;
            case "ZoomSto": C.S.ZoomMemory = Window; break;
            case "ZoomRcl":
                if (C.S.ZoomMemory is { Length: 6 } m) ApplyWindow(m);
                break;
        }
        Reset();
    }

    private void ZoomFit()
    {
        var ys = new List<double>();
        foreach (int i in Active())
        {
            var f = F(i);
            for (int k = 0; k <= 400; k++)
            {
                double y = f(Xmin + (Xmax - Xmin) * k / 400);
                if (double.IsFinite(y)) ys.Add(y);
            }
        }
        if (ys.Count == 0) return;
        ys.Sort();
        double q1 = ys[(int)(ys.Count * 0.02)], q99 = ys[(int)(ys.Count * 0.98) - (ys.Count > 50 ? 1 : 0)];
        double spread = Math.Max(q99 - q1, 1e-9);
        double lo = ys[0] < q1 - 3 * spread ? q1 : ys[0];   // ignore values shooting off at asymptotes
        double hi = ys[^1] > q99 + 3 * spread ? q99 : ys[^1];
        if (hi - lo < 1e-9) { lo -= 1; hi += 1; }
        double padY = (hi - lo) * 0.06;
        SetWindow(Xmin, Xmax, lo - padY, hi + padY, null, NiceStep((hi - lo) / 8));
    }

    private void ZoomAt(double x, double y, double factor, bool remember = true)
    {
        double xw = (Xmax - Xmin) / factor, yw = (Ymax - Ymin) / factor;
        double fx = (x - Xmin) / (Xmax - Xmin), fy = (y - Ymin) / (Ymax - Ymin);
        SetWindow(x - fx * xw, x + (1 - fx) * xw, y - fy * yw, y + (1 - fy) * yw, remember: remember);
    }

    // ------------------------------------------------------------------ keys

    private static bool StartsNumber(string t) =>
        t.Length > 0 && (char.IsAsciiDigit(t[0]) || t is "." or "-" or "π" or "(" or "ᴇ");

    public override bool Handle(KeyAction a)
    {
        if (_input is not null) return HandleInput(a);

        if (a.IsText && _mode is Mode.Trace or Mode.Calc && StartsNumber(a.Text!))
        {
            _input = a.Text;
            return true;
        }

        switch (a.Cmd)
        {
            case Cmd.Left:
            case Cmd.Right:
            {
                int dir = a.Cmd == Cmd.Right ? 1 : -1;
                switch (_mode)
                {
                    case Mode.Plain:
                        StartFree();
                        break;
                    case Mode.Free or Mode.ZoomPick or Mode.Box:
                        _cx = Math.Clamp(SnapX(_cx + dir * StepX), Xmin, Xmax);
                        break;
                    default:
                        TraceStep(dir);
                        break;
                }
                _label = null;
                if (_mode != Mode.Calc) _extra = null;
                return true;
            }
            case Cmd.Up:
            case Cmd.Down:
            {
                int dir = a.Cmd == Cmd.Up ? 1 : -1;
                switch (_mode)
                {
                    case Mode.Plain:
                        StartFree();
                        break;
                    case Mode.Free or Mode.ZoomPick or Mode.Box:
                        _cy = Math.Clamp(_cy + dir * StepY, Ymin, Ymax);
                        break;
                    default:
                        SwitchFunction(-dir);
                        break;
                }
                return true;
            }
            case Cmd.Enter:
                switch (_mode)
                {
                    case Mode.Trace:   // QuickZoom: centre the window on the cursor
                    {
                        double dx = _cx - (Xmin + Xmax) / 2;
                        double dy = double.IsFinite(_cy) ? _cy - (Ymin + Ymax) / 2 : 0;
                        SetWindow(Xmin + dx, Xmax + dx, Ymin + dy, Ymax + dy);
                        break;
                    }
                    case Mode.Calc: Confirm(); break;
                    case Mode.ZoomPick: ZoomAt(_cx, _cy, _zoomFactor); break;
                    case Mode.Box:
                        if (_boxStart is not { } s) _boxStart = (_cx, _cy);
                        else if (Math.Abs(_cx - s.X) > StepX / 2 && Math.Abs(_cy - s.Y) > StepY / 2)
                        {
                            SetWindow(Math.Min(s.X, _cx), Math.Max(s.X, _cx), Math.Min(s.Y, _cy), Math.Max(s.Y, _cy));
                            Reset();
                        }
                        break;
                }
                return true;
            case Cmd.Clear:
                if (_mode == Mode.Plain && _shades.Count + _tangents.Count + _marks.Count == 0 && _label is null) return false;
                Reset();
                return true;
            case Cmd.Graph:
                Reset();
                return true;
            case Cmd.Trace:
                BeginTrace();
                return true;
            default:
                return false;
        }
    }

    private bool HandleInput(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Text:
                _input += a.Text;
                return true;
            case Cmd.Backspace or Cmd.Del:
                if (_input!.Length > 0) _input = _input[..^1];
                return true;
            case Cmd.Clear:
                _input = _input!.Length > 0 ? "" : null;
                return true;
            case Cmd.Enter:
            {
                string src = _input!;
                _input = null;
                if (src.Trim().Length == 0) return true;
                try
                {
                    double x = C.Env.Evaluate(src);
                    if (x < Xmin || x > Xmax) throw new CalcError(ErrorKind.Invalid);
                    _cx = x;
                    _cy = Eval(_fi, x);
                    if (_mode == Mode.Calc && _kind is CalcKind.Derivative or CalcKind.Tangent) UpdateDerivative();
                    else if (_mode == Mode.Calc) Confirm();
                }
                catch (CalcError e)
                {
                    C.ShowError(e, onGoto: () => _input = src);
                }
                return true;
            }
            case Cmd.Quit or Cmd.YEdit or Cmd.Window or Cmd.Graph or Cmd.Table or Cmd.Mode:
                _input = null;
                return false;
            default:
                return true;
        }
    }

    private void StartFree()
    {
        _mode = Mode.Free;
        _cx = SnapX((Xmin + Xmax) / 2);
        _cy = (Ymin + Ymax) / 2;
    }

    private void TraceStep(int dir)
    {
        _cx = SnapX(_cx + dir * StepX);
        double w = Xmax - Xmin;
        if (_cx > Xmax + StepX / 2) SetWindow(Xmin + w / 4, Xmax + w / 4, Ymin, Ymax, remember: false);
        if (_cx < Xmin - StepX / 2) SetWindow(Xmin - w / 4, Xmax - w / 4, Ymin, Ymax, remember: false);
        _cy = Eval(_fi, _cx);
        if (_mode == Mode.Calc && _kind is CalcKind.Derivative or CalcKind.Tangent) UpdateDerivative();
    }

    private void SwitchFunction(int dir)
    {
        var act = Active();
        if (act.Count == 0) return;
        int i = act.IndexOf(_fi);
        _fi = act[((i < 0 ? 0 : i + dir) % act.Count + act.Count) % act.Count];
        _cy = Eval(_fi, _cx);
        if (_mode == Mode.Calc && _kind is CalcKind.Derivative or CalcKind.Tangent) UpdateDerivative();
    }

    private void UpdateDerivative()
    {
        var (m, ok) = Numerics.DerivativeChecked(F(_fi), _cx);
        if (ok)
        {
            m = Clean(m, 1);
            _extra = "dy/dx=" + C.Fmt(m);
            _liveTangent = new Tangent(_fi, _cx, _cy, m);
        }
        else
        {
            _extra = double.IsFinite(_cy) ? "dy/dx does not exist here" : "f is undefined here";
            _liveTangent = null;
        }
    }

    private string[] Prompts => _kind switch
    {
        CalcKind.Intersect => ["First curve?", "Second curve?", "Guess?"],
        CalcKind.Integral => ["Lower Limit?", "Upper Limit?"],
        CalcKind.Zero or CalcKind.Minimum or CalcKind.Maximum or CalcKind.Inflection => ["Left Bound?", "Right Bound?", "Guess?"],
        CalcKind.Tangent => ["Tangent at? (ENTER)"],
        _ => [],
    };

    private void Confirm()
    {
        switch (_kind)
        {
            case CalcKind.Value:
                _mode = Mode.Trace;
                return;
            case CalcKind.Derivative:
                if (_liveTangent is { } t) C.Env.Set("Ans", t.M);
                return;
            case CalcKind.Tangent:
            {
                UpdateDerivative();
                if (_liveTangent is not { } lt) return;
                _tangents.Add(lt);
                _marks.Add(new Mark(lt.X0, lt.Y0, _fi));
                double b = Clean(lt.Y0 - lt.M * lt.X0, 1);
                _label = "Tangent";
                _extra = $"y={C.Fmt(lt.M)}x{(b < 0 ? "-" : "+")}{C.Fmt(Math.Abs(b))}";
                C.Env.Set("Ans", lt.M);
                _liveTangent = null;
                _mode = Mode.Trace;
                return;
            }
            case CalcKind.Intersect:
                if (_step == 0)
                {
                    _curve1 = _fi;
                    _step = 1;
                    SwitchFunction(1);
                }
                else if (_step == 1)
                {
                    if (_fi == _curve1) SwitchFunction(1);
                    else _step = 2;
                }
                else Compute();
                return;
            default:
                if (_step == 0) { _left = _cx; _step = 1; }
                else if (_step == 1)
                {
                    _right = _cx;
                    if (_right < _left) (_left, _right) = (_right, _left);
                    if (_kind == CalcKind.Integral) Compute();
                    else _step = 2;
                }
                else Compute();
                return;
        }
    }

    private void Compute()
    {
        var f = F(_fi);
        double guess = _cx;
        double scaleX = Xmax - Xmin;
        double x;
        string label;
        try
        {
            switch (_kind)
            {
                case CalcKind.Zero:
                {
                    var roots = Numerics.FindRoots(f, _left, _right, 800);
                    if (roots.Count == 0) throw new CalcError(ErrorKind.NoSignChange);
                    x = roots.MinBy(r => Math.Abs(r - guess));
                    label = "Zero";
                    break;
                }
                case CalcKind.Minimum:
                case CalcKind.Maximum:
                {
                    bool max = _kind == CalcKind.Maximum;
                    var c = Numerics.FindExtrema(f, _left, _right, max, 800);
                    x = c.Count > 0 ? c.MinBy(r => Math.Abs(r - guess)) : Numerics.GlobalExtremum(f, _left, _right, max);
                    if (double.IsNaN(x)) throw new CalcError(ErrorKind.Domain);
                    label = max ? "Maximum" : "Minimum";
                    break;
                }
                case CalcKind.Inflection:
                {
                    var pts = Numerics.FindInflections(f, _left, _right, 800);
                    if (pts.Count == 0) throw new CalcError(ErrorKind.NoSignChange);
                    x = pts.MinBy(r => Math.Abs(r - guess));
                    label = "Inflection";
                    break;
                }
                case CalcKind.Intersect:
                {
                    var g = F(_curve1);
                    Func<double, double> h = t => f(t) - g(t);
                    var roots = Numerics.FindRoots(h, Xmin, Xmax, 1000);
                    if (roots.Count == 0) roots = Numerics.FindRoots(h, Xmin - 2 * scaleX, Xmax + 2 * scaleX, 2000);
                    if (roots.Count == 0) throw new CalcError(ErrorKind.NoSignChange);
                    x = roots.MinBy(r => Math.Abs(r - guess));
                    label = "Intersection";
                    break;
                }
                case CalcKind.Integral:
                {
                    var strict = C.Env.Compile(C.S.Y[_fi].Parsed!, "X", lenient: false);
                    var (v, ok) = Numerics.Integrate(strict, _left, _right);
                    if (!ok) throw new CalcError(ErrorKind.TolNotMet);
                    v = Clean(v, 1e-3);
                    _shades.Add(new Shade(_fi, _left, _right));
                    _label = "∫f(x)dx=" + C.Fmt(v);
                    _extra = null;
                    C.Env.Set("Ans", v);
                    _mode = Mode.Trace;
                    return;
                }
                default:
                    return;
            }
        }
        catch (CalcError e)
        {
            _mode = Mode.Trace;
            _label = null;
            C.ShowError(e);
            return;
        }

        x = Clean(x, scaleX);
        _cx = x;
        _cy = f(x);
        if (_kind == CalcKind.Zero) _cy = 0;
        _marks.Add(new Mark(_cx, _cy, _fi));
        _label = label;
        _extra = null;
        C.Env.Set("Ans", x);
        _mode = Mode.Trace;
    }

    // ------------------------------------------------------------------ mouse

    public override void MouseDown(Point p, MouseButton button, int clicks)
    {
        if (!_r.Contains(p)) return;
        if (button == MouseButton.Left)
        {
            _dragStart = p;
            _dragWindow = Window;
            _dragging = false;
        }
        else if (button == MouseButton.Right)
        {
            _boxPx1 = p;
            _boxPx2 = p;
        }
    }

    public override void MouseMove(Point p)
    {
        if (_boxPx1 is not null)
        {
            _boxPx2 = p;
            return;
        }
        if (_dragStart is not { } s || _dragWindow is not { } w) return;
        if (!_dragging && (p - s).Length < 4) return;
        _dragging = true;
        double dx = (p.X - s.X) / _r.Width * (w[1] - w[0]);
        double dy = (p.Y - s.Y) / _r.Height * (w[4] - w[3]);
        SetWindow(w[0] - dx, w[1] - dx, w[3] + dy, w[4] + dy, remember: false);
        if (_mode is Mode.Trace or Mode.Calc) _cy = Eval(_fi, _cx);
    }

    public override void MouseUp(Point p, MouseButton button)
    {
        if (button == MouseButton.Right && _boxPx1 is { } b1 && _boxPx2 is { } b2)
        {
            _boxPx1 = _boxPx2 = null;
            if (Math.Abs(b2.X - b1.X) > 8 && Math.Abs(b2.Y - b1.Y) > 8)
            {
                SetWindow(MX(Math.Min(b1.X, b2.X)), MX(Math.Max(b1.X, b2.X)), MY(Math.Max(b1.Y, b2.Y)), MY(Math.Min(b1.Y, b2.Y)));
                Reset();
            }
            return;
        }
        if (button != MouseButton.Left || _dragStart is null) return;
        bool click = !_dragging;
        if (_dragging) _prevWindow = _dragWindow;
        _dragStart = null;
        _dragging = false;
        if (click) Click(p);
    }

    public override void Wheel(Point p, int delta)
    {
        if (!_r.Contains(p)) return;
        ZoomAt(MX(p.X), MY(p.Y), Math.Pow(1.2, delta / 120.0), remember: false);
        if (_mode is Mode.Trace or Mode.Calc) _cy = Eval(_fi, _cx);
    }

    private void Click(Point p)
    {
        double x = SnapX(MX(p.X));
        if (_mode == Mode.ZoomPick)
        {
            ZoomAt(MX(p.X), MY(p.Y), _zoomFactor);
            return;
        }
        if (_mode == Mode.Box)
        {
            _cx = MX(p.X);
            _cy = MY(p.Y);
            Handle(Cmd.Enter);
            return;
        }

        // Nearest curve under the pointer (within a few pixels)
        int best = -1;
        double bestD = Math.Max(12, C.Fs * 0.8);
        foreach (int i in Active())
        {
            double y = Eval(i, x);
            if (!double.IsFinite(y)) continue;
            double d = Math.Abs(PY(y) - p.Y);
            if (d < bestD) { bestD = d; best = i; }
        }

        if (_mode == Mode.Calc)
        {
            if (best >= 0 && (_kind == CalcKind.Intersect && _step < 2)) _fi = best;
            _cx = x;
            _cy = Eval(_fi, _cx);
            if (_kind is CalcKind.Derivative or CalcKind.Tangent) UpdateDerivative();
            return;
        }
        if (best >= 0)
        {
            _mode = Mode.Trace;
            _fi = best;
            _cx = x;
            _cy = Eval(best, x);
            _label = _extra = null;
        }
        else
        {
            _mode = Mode.Free;
            _cx = x;
            _cy = MY(p.Y);
        }
    }

    // ------------------------------------------------------------------ rendering

    public override void Render(Gfx g, Rect r)
    {
        _r = r;
        if (!WindowOk)
        {
            g.TextLine("ERR:WINDOW RANGE", r.Left + 12, r.Top + 8, g.T.Error, bold: true);
            g.TextLine("Xmin must be < Xmax and Ymin < Ymax (WINDOW)", r.Left + 12, r.Top + 8 + g.LineH, g.T.Dim, g.Fs * 0.8, mono: false);
            return;
        }

        var dc = g.Dc;
        dc.PushClip(new RectangleGeometry(r));

        EnsurePlots(g);
        DrawGrid(g);

        foreach (var s in _shades) DrawIntegralShade(g, s);
        foreach (var p in _plots)
            if (p.Fill is not null)
            {
                var b = g.T.FuncBrush(p.Fi).Clone();
                b.Opacity = 0.22;
                dc.DrawGeometry(b, null, p.Fill);
            }

        DrawAxes(g);

        foreach (var p in _plots)
        {
            var brush = g.T.FuncBrush(p.Fi);
            if (p.Dots is not null)
            {
                foreach (var d in p.Dots) dc.DrawRectangle(brush, null, new Rect(d.X - 1.2, d.Y - 1.2, 2.4, 2.4));
                continue;
            }
            if (p.Line is null) continue;
            var pen = p.Style switch
            {
                LineStyle.Thick => new Pen(brush, 4.2),
                LineStyle.Dotted => new Pen(brush, 2.6) { DashStyle = new DashStyle([0.01, 2.4], 0), DashCap = PenLineCap.Round },
                _ => new Pen(brush, 2.4),
            };
            pen.LineJoin = PenLineJoin.Round;
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            dc.DrawGeometry(null, pen, p.Line);
        }

        foreach (var t in _tangents) DrawTangent(g, t, 1.0);
        if (_liveTangent is { } lt) DrawTangent(g, lt, 0.55);
        foreach (var m in _marks) DrawPoint(g, m.X, m.Y, g.T.FuncBrush(m.Fi), 4.5);

        if (_mode == Mode.Calc && _kind is not (CalcKind.Value or CalcKind.Derivative or CalcKind.Tangent))
        {
            if (_step >= 1 && _kind != CalcKind.Intersect) DrawBound(g, _left, true);
            if (_step >= 2 && _kind != CalcKind.Intersect) DrawBound(g, _right, false);
        }

        if (_boxStart is { } bs)
            DrawBox(g, new Point(PX(bs.X), PY(bs.Y)), new Point(PX(_cx), PY(_cy)));
        if (_boxPx1 is { } p1 && _boxPx2 is { } p2) DrawBox(g, p1, p2);

        DrawCursor(g);
        dc.Pop();

        DrawHud(g);
    }

    private void EnsurePlots(Gfx g)
    {
        string key = string.Join("|", C.Version, Xmin, Xmax, Ymin, Ymax, C.V("Xres"), _r.Width, _r.Height,
            C.S.Settings.DotMode, C.S.Settings.Degrees);
        if (key == _cacheKey) return;
        _cacheKey = key;
        _plots = [.. Active().Select(i => BuildPlot(i))];
    }

    private Plot BuildPlot(int fi)
    {
        var f = F(fi);
        var style = C.S.Y[fi].Style;
        int n = Math.Max(16, (int)Math.Ceiling(_r.Width / Math.Clamp(C.V("Xres"), 1, 8)));
        double top = _r.Top - 2 * _r.Height, bottom = _r.Bottom + 2 * _r.Height;
        double ClampY(double py) => Math.Clamp(py, top, bottom);

        if (C.S.Settings.DotMode)
        {
            var dots = new List<Point>();
            for (int k = 0; k <= n; k++)
            {
                double x = Xmin + (Xmax - Xmin) * k / n, y = f(x);
                if (double.IsFinite(y)) dots.Add(new Point(PX(x), ClampY(PY(y))));
            }
            return new Plot { Fi = fi, Style = style, Dots = dots };
        }

        var polys = new List<List<Point>>();
        List<Point>? cur = null;
        int budget = 250_000;

        void Emit(double x, double y)
        {
            if (cur is null)
            {
                cur = [];
                polys.Add(cur);
            }
            cur.Add(new Point(PX(x), ClampY(PY(y))));
        }

        void Segment(double xa, double ya, double xb, double yb, int depth)
        {
            bool fa = double.IsFinite(ya), fb = double.IsFinite(yb);
            if (!fa && !fb) return;
            if (fa && fb)
            {
                double pa = PY(ya), pb = PY(yb);
                double dy = Math.Abs(pb - pa);
                bool sameSideOff = (pa < _r.Top && pb < _r.Top) || (pa > _r.Bottom && pb > _r.Bottom);
                if (dy > 1.5 && depth < 11 && !sameSideOff && budget-- > 0)
                {
                    double xm = (xa + xb) / 2, ym = f(xm);
                    Segment(xa, ya, xm, ym, depth + 1);
                    Segment(xm, ym, xb, yb, depth + 1);
                    return;
                }
                if (cur is null) Emit(xa, ya);
                if (depth >= 11 && dy > 6)
                {
                    cur = null;   // a jump this sharp is a discontinuity (asymptote or step), not a steep curve
                }
                Emit(xb, yb);
                return;
            }
            // One end is undefined: find the edge of the domain so curves like √x start exactly at 0.
            double lo = xa, hi = xb, ylo = ya, yhi = yb;
            for (int i = 0; i < 30; i++)
            {
                double m = (lo + hi) / 2, ym = f(m);
                if (double.IsFinite(ym) == fa) { lo = m; ylo = ym; } else { hi = m; yhi = ym; }
            }
            if (fa)
            {
                if (cur is null) Emit(xa, ya);
                Emit(lo, ylo);
                cur = null;
            }
            else
            {
                cur = null;
                Emit(hi, yhi);
                Emit(xb, yb);
            }
        }

        double x0 = Xmin, y0 = f(x0);
        if (double.IsFinite(y0)) Emit(x0, y0);
        for (int k = 1; k <= n; k++)
        {
            double x1 = Xmin + (Xmax - Xmin) * k / n, y1 = f(x1);
            Segment(x0, y0, x1, y1, 0);
            x0 = x1;
            y0 = y1;
        }

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            foreach (var poly in polys)
            {
                if (poly.Count < 2)
                {
                    if (poly.Count == 1)
                    {
                        ctx.BeginFigure(poly[0], false, false);
                        ctx.LineTo(poly[0] + new Vector(0.01, 0), true, false);
                    }
                    continue;
                }
                ctx.BeginFigure(poly[0], false, false);
                ctx.PolyLineTo(poly.Skip(1).ToList(), true, true);
            }
        }
        line.Freeze();

        StreamGeometry? fill = null;
        if (style is LineStyle.ShadeAbove or LineStyle.ShadeBelow)
        {
            double edge = style == LineStyle.ShadeAbove ? _r.Top : _r.Bottom;
            fill = new StreamGeometry();
            using (var ctx = fill.Open())
            {
                foreach (var poly in polys.Where(p => p.Count >= 2))
                {
                    ctx.BeginFigure(new Point(poly[0].X, edge), true, true);
                    ctx.PolyLineTo(poly, false, false);
                    ctx.LineTo(new Point(poly[^1].X, edge), false, false);
                }
            }
            fill.Freeze();
        }
        return new Plot { Fi = fi, Style = style, Line = line, Fill = fill };
    }

    private void DrawIntegralShade(Gfx g, Shade s)
    {
        var f = F(s.Fi);
        double y0 = Math.Clamp(PY(0), _r.Top - 10, _r.Bottom + 10);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            const int n = 400;
            bool open = false;
            double lastX = 0;
            for (int k = 0; k <= n; k++)
            {
                double x = s.A + (s.B - s.A) * k / n, y = f(x);
                if (!double.IsFinite(y))
                {
                    if (open) ctx.LineTo(new Point(lastX, y0), false, false);
                    open = false;
                    continue;
                }
                var p = new Point(PX(x), Math.Clamp(PY(y), _r.Top - 10, _r.Bottom + 10));
                if (!open)
                {
                    ctx.BeginFigure(new Point(p.X, y0), true, true);
                    open = true;
                }
                ctx.LineTo(p, false, false);
                lastX = p.X;
            }
            if (open) ctx.LineTo(new Point(lastX, y0), false, false);
        }
        var b = g.T.FuncBrush(s.Fi).Clone();
        b.Opacity = 0.32;
        g.Dc.DrawGeometry(b, null, geo);
    }

    private void DrawTangent(Gfx g, Tangent t, double opacity)
    {
        double xa = Xmin - (Xmax - Xmin), xb = Xmax + (Xmax - Xmin);
        var a = new Point(PX(xa), PY(t.Y0 + t.M * (xa - t.X0)));
        var b = new Point(PX(xb), PY(t.Y0 + t.M * (xb - t.X0)));
        var brush = g.T.Text.Clone();
        brush.Opacity = opacity * 0.8;
        g.Dc.DrawLine(new Pen(brush, 1.6) { DashStyle = new DashStyle([6, 4], 0) }, a, b);
    }

    private void DrawPoint(Gfx g, double x, double y, Brush b, double rad)
    {
        if (!double.IsFinite(y)) return;
        g.Dc.DrawEllipse(b, new Pen(g.T.ScreenBg, 2), new Point(PX(x), PY(y)), rad, rad);
    }

    private void DrawBound(Gfx g, double x, bool left)
    {
        double px = PX(x);
        var brush = g.T.Accent.Clone();
        brush.Opacity = 0.6;
        g.Dc.DrawLine(new Pen(brush, 1.4) { DashStyle = new DashStyle([3, 3], 0) }, new Point(px, _r.Top), new Point(px, _r.Bottom));
        double s = 7, y = _r.Top + 10;
        var tri = new StreamGeometry();
        using (var ctx = tri.Open())
        {
            ctx.BeginFigure(new Point(px, y), true, true);
            ctx.LineTo(new Point(left ? px - s : px + s, y - s), false, false);
            ctx.LineTo(new Point(left ? px - s : px + s, y + s), false, false);
        }
        g.Dc.DrawGeometry(g.T.Accent, null, tri);
    }

    private static void DrawBox(Gfx g, Point a, Point b)
    {
        var rect = new Rect(a, b);
        var fill = g.T.Accent.Clone();
        fill.Opacity = 0.12;
        g.Dc.DrawRectangle(fill, new Pen(g.T.Accent, 1.4) { DashStyle = new DashStyle([4, 3], 0) }, rect);
    }

    private void DrawCursor(Gfx g)
    {
        if (_mode == Mode.Plain) return;
        double px = PX(_cx), py = PY(_cy);
        if (_mode is Mode.Free or Mode.ZoomPick or Mode.Box || _fi < 0)
        {
            var pen = new Pen(g.T.Text, 1.6);
            g.Dc.DrawLine(pen, new Point(px - 9, py), new Point(px + 9, py));
            g.Dc.DrawLine(pen, new Point(px, py - 9), new Point(px, py + 9));
            return;
        }
        if (!double.IsFinite(_cy)) return;
        var b = g.T.FuncBrush(_fi);
        var guide = b.Clone();
        guide.Opacity = 0.35;
        var gp = new Pen(guide, 1) { DashStyle = new DashStyle([3, 3], 0) };
        g.Dc.DrawLine(gp, new Point(px, _r.Top), new Point(px, _r.Bottom));
        g.Dc.DrawEllipse(null, new Pen(b, 2.5), new Point(px, py), 7, 7);
        g.Dc.DrawEllipse(b, null, new Point(px, py), 2.5, 2.5);
    }

    private void DrawGrid(Gfx g)
    {
        int mode = C.S.Settings.Grid;
        if (mode == 0) return;
        double xs = C.V("Xscl"), ys = C.V("Yscl");
        if (xs <= 0 || ys <= 0) return;
        double spX = xs / (Xmax - Xmin) * _r.Width, spY = ys / (Ymax - Ymin) * _r.Height;
        if (spX < 6 || spY < 6) return;
        long i0 = (long)Math.Ceiling(Xmin / xs), i1 = (long)Math.Floor(Xmax / xs);
        long j0 = (long)Math.Ceiling(Ymin / ys), j1 = (long)Math.Floor(Ymax / ys);
        if (mode == 2)
        {
            var pen = new Pen(g.T.Grid, 1);
            for (long i = i0; i <= i1; i++) { double x = Math.Round(PX(i * xs)) + 0.5; g.Dc.DrawLine(pen, new Point(x, _r.Top), new Point(x, _r.Bottom)); }
            for (long j = j0; j <= j1; j++) { double y = Math.Round(PY(j * ys)) + 0.5; g.Dc.DrawLine(pen, new Point(_r.Left, y), new Point(_r.Right, y)); }
        }
        else if ((i1 - i0 + 1) * (j1 - j0 + 1) < 40000)
        {
            for (long i = i0; i <= i1; i++)
                for (long j = j0; j <= j1; j++)
                    g.Dc.DrawRectangle(g.T.GridMajor, null, new Rect(PX(i * xs) - 1, PY(j * ys) - 1, 2, 2));
        }
    }

    public static double NiceStep(double raw)
    {
        if (raw <= 0 || !double.IsFinite(raw)) return 1;
        double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double m = raw / p;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p;
    }

    /// <summary>If Xscl is a simple fraction of π, returns its denominator (for labels like π/2).</summary>
    private static int PiDenominator(double scl)
    {
        foreach (int q in new[] { 1, 2, 3, 4, 6, 12 })
        {
            double k = scl / Math.PI * q;
            if (Math.Abs(k - Math.Round(k)) < 1e-6 && Math.Round(k) >= 1) return q;
        }
        return 0;
    }

    private static string PiLabel(long num, int den)
    {
        long gcd = Gcd(Math.Abs(num), den);
        num /= gcd;
        long d = den / gcd;
        string n = num switch { 1 => "π", -1 => "-π", _ => num + "π" };
        return d == 1 ? n : n + "/" + d;
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return Math.Max(a, 1);
    }

    private void DrawAxes(Gfx g)
    {
        var set = C.S.Settings;
        double ax = PX(0), ay = PY(0);
        bool xAxis = Ymin <= 0 && Ymax >= 0, yAxis = Xmin <= 0 && Xmax >= 0;
        var axisPen = new Pen(g.T.Axis, 1.3);
        double labelFs = Math.Max(10, g.Fs * 0.62);

        if (set.Axes)
        {
            if (xAxis) g.Dc.DrawLine(axisPen, new Point(_r.Left, Math.Round(ay) + 0.5), new Point(_r.Right, Math.Round(ay) + 0.5));
            if (yAxis) g.Dc.DrawLine(axisPen, new Point(Math.Round(ax) + 0.5, _r.Top), new Point(Math.Round(ax) + 0.5, _r.Bottom));

            // Ticks every Xscl / Yscl, when they are not too dense to read
            double xs = C.V("Xscl"), ys = C.V("Yscl");
            if (xAxis && xs > 0 && xs / (Xmax - Xmin) * _r.Width >= 5)
                for (long i = (long)Math.Ceiling(Xmin / xs); i <= (long)Math.Floor(Xmax / xs); i++)
                    g.Dc.DrawLine(axisPen, new Point(PX(i * xs), ay - 4), new Point(PX(i * xs), ay + 4));
            if (yAxis && ys > 0 && ys / (Ymax - Ymin) * _r.Height >= 5)
                for (long j = (long)Math.Ceiling(Ymin / ys); j <= (long)Math.Floor(Ymax / ys); j++)
                    g.Dc.DrawLine(axisPen, new Point(ax - 4, PY(j * ys)), new Point(ax + 4, PY(j * ys)));
        }

        if (!set.Labels) return;

        // x labels: multiples of π when Xscl is a fraction of π, otherwise a 1-2-5 step
        double lh = labelFs * 1.35;
        double ly = Math.Clamp(ay + 5, _r.Top + 2, _r.Bottom - lh - 2);
        double minGap = g.Width("-00000", labelFs) + 14;
        int piDen = PiDenominator(C.V("Xscl"));
        if (piDen > 0)
        {
            double unit = Math.PI / piDen;
            long every = Math.Max(1, (long)Math.Ceiling(minGap / (unit / (Xmax - Xmin) * _r.Width)));
            for (long k = (long)Math.Ceiling(Xmin / unit / every) * every; k * unit <= Xmax; k += every)
                if (k != 0) Label(g, PiLabel(k, piDen), PX(k * unit), ly, labelFs, center: true);
        }
        else
        {
            double step = NiceStep(minGap / _r.Width * (Xmax - Xmin));
            for (long k = (long)Math.Ceiling(Xmin / step); k * step <= Xmax; k++)
                if (k != 0) Label(g, NumberFormat.Format(k * step, sig: 6), PX(k * step), ly, labelFs, center: true);
        }

        double ystep = NiceStep(lh * 2.4 / _r.Height * (Ymax - Ymin));
        for (long k = (long)Math.Ceiling(Ymin / ystep); k * ystep <= Ymax; k++)
        {
            if (k == 0) continue;
            string s = NumberFormat.Format(k * ystep, sig: 6);
            double w = g.Width(s, labelFs);
            double lx = Math.Clamp(ax - w - 7, _r.Left + 3, _r.Right - w - 3);
            Label(g, s, lx, PY(k * ystep) - lh / 2, labelFs, center: false);
        }
    }

    private void Label(Gfx g, string s, double x, double y, double fs, bool center)
    {
        var ft = g.Make(s, g.T.Dim, fs);
        double lx = center ? x - ft.Width / 2 : x;
        // Skip labels that would be cut off at the edge of the screen.
        if (lx < _r.Left + 1 || lx + ft.Width > _r.Right - 1 || y < _r.Top + 1 || y + ft.Height > _r.Bottom - 1) return;
        g.Dc.DrawRectangle(g.T.ScreenBg, null, new Rect(lx - 2, y, ft.Width + 4, ft.Height));
        g.Dc.DrawText(ft, new Point(lx, y));
    }

    private void DrawHud(Gfx g)
    {
        var set = C.S.Settings;
        double pad = 8;
        double fs = g.Fs * 0.85;
        double lh = fs * 1.4;

        // Top: the traced function
        if (_mode is Mode.Trace or Mode.Calc && _fi >= 0)
        {
            string top = YEditorView.Name(_fi) + "=" + C.S.Y[_fi].Text;
            var ft = g.Make(top, g.T.FuncBrush(_fi), fs, bold: true);
            var box = new Rect(_r.Left + pad, _r.Top + pad, Math.Min(ft.Width + 16, _r.Width - 2 * pad), lh);
            g.RoundRect(box, g.T.Panel, g.T.PanelBorder, 6);
            g.Dc.PushClip(new RectangleGeometry(box));
            g.Dc.DrawText(ft, new Point(box.Left + 8, box.Top + (lh - ft.Height) / 2));
            g.Dc.Pop();
        }

        // Bottom: prompt / result / coordinates
        var lines = new List<(string Text, Brush Brush, bool Bold)>();
        if (_mode == Mode.Calc)
        {
            var prompts = Prompts;
            if (_step < prompts.Length) lines.Add((prompts[_step], g.T.Accent, true));
        }
        if (_mode == Mode.ZoomPick) lines.Add(($"Zoom {(_zoomFactor > 1 ? "In" : "Out")}: move the cursor, press ENTER", g.T.Accent, true));
        if (_mode == Mode.Box) lines.Add((_boxStart is null ? "ZBox: move to one corner, ENTER" : "ZBox: move to the opposite corner, ENTER", g.T.Accent, true));
        if (_label is not null) lines.Add((_label, g.T.Text, true));
        if (_extra is not null) lines.Add((_extra, g.T.Text, true));

        if (_input is not null)
            lines.Add(("X=" + _input + (C.CursorOn ? "▏" : " "), g.T.Text, true));
        else if (_mode != Mode.Plain && set.Coords)
        {
            string xs = "X=" + C.FmtFit(_cx, 12);
            string ys = "Y=" + (double.IsFinite(_cy) ? C.FmtFit(_cy, 12) : "undefined");
            lines.Add((xs + "    " + ys, g.T.Text, false));
        }
        if (lines.Count == 0) return;

        double maxW = lines.Max(l => g.Width(l.Text, fs, bold: l.Bold));
        double h = lines.Count * lh + 6;
        var panel = new Rect(_r.Left + pad, _r.Bottom - pad - h, Math.Min(maxW + 20, _r.Width - 2 * pad), h);
        g.RoundRect(panel, g.T.Panel, g.T.PanelBorder, 6);
        double y = panel.Top + 3;
        foreach (var (text, brush, bold) in lines)
        {
            var ft = g.Make(text, brush, fs, bold: bold);
            g.Dc.DrawText(ft, new Point(panel.Left + 10, y + (lh - ft.Height) / 2));
            y += lh;
        }
    }
}
