namespace Tangent.Engine;

public static class Numerics
{
    // ---------------------------------------------------------------- derivatives

    /// <summary>Central difference with two rounds of Richardson extrapolation (error O(h⁶)).</summary>
    public static double Derivative(Func<double, double> f, double x)
    {
        double h = 1e-3 * Math.Max(1, Math.Abs(x));
        double D(double s) => (f(x + s) - f(x - s)) / (2 * s);
        double d1 = D(h), d2 = D(h / 2), d3 = D(h / 4);
        double r1 = (4 * d2 - d1) / 3, r2 = (4 * d3 - d2) / 3;
        return (16 * r2 - r1) / 15;
    }

    /// <summary>
    /// Derivative that knows when it does not exist: corners (|x| at 0), cusps and vertical tangents (∛x at 0),
    /// and points off the domain report <c>Exists = false</c> instead of a misleading number.
    /// </summary>
    public static (double Value, bool Exists) DerivativeChecked(Func<double, double> f, double x)
    {
        double fx = f(x);
        if (!double.IsFinite(fx)) return (double.NaN, false);

        double h = 1e-4 * Math.Max(1, Math.Abs(x));
        double right = OneSided(f, x, fx, h), left = OneSided(f, x, fx, -h);
        if (!double.IsFinite(right) || !double.IsFinite(left)) return (double.NaN, false);
        double scale = 1 + Math.Abs(left) + Math.Abs(right);
        if (Math.Abs(left - right) > 1e-3 * scale) return (double.NaN, false);

        double central = Derivative(f, x);
        if (!double.IsFinite(central)) return (double.NaN, false);

        // A vertical tangent shows up as a slope that keeps growing as h shrinks.
        double c1 = (f(x + h) - f(x - h)) / (2 * h);
        double c2 = (f(x + h / 100) - f(x - h / 100)) / (2 * h / 100);
        if (Math.Abs(c2) > 4 * Math.Abs(c1) + 1e3) return (double.NaN, false);

        return (central, true);
    }

    /// <summary>One-sided difference with Richardson extrapolation; h may be negative (left side).</summary>
    private static double OneSided(Func<double, double> f, double x, double fx, double h)
    {
        double D(double s) => (f(x + s) - fx) / s;
        double d1 = D(h), d2 = D(h / 2), d3 = D(h / 4);
        double r1 = 2 * d2 - d1, r2 = 2 * d3 - d2;
        return (4 * r2 - r1) / 3;
    }

    public static double SecondDerivative(Func<double, double> f, double x, double h)
    {
        return (f(x + h) - 2 * f(x) + f(x - h)) / (h * h);
    }

    // ---------------------------------------------------------------- integration

    private static readonly double[] Xgk =
    [
        0.991455371120812639206854697526329, 0.949107912342758524526189684047851,
        0.864864423359769072789712788640926, 0.741531185599394439863864773280788,
        0.586087235467691130294144845693013, 0.405845151377397166906606412076961,
        0.207784955007898467600689403773245, 0.000000000000000000000000000000000,
    ];

    private static readonly double[] Wgk =
    [
        0.022935322010529224963732008058970, 0.063092092629978553290700663189204,
        0.104790010322250183839876322541518, 0.140653259715525918745189590510238,
        0.169004726639267902826583426598550, 0.190350578064785409913256402421014,
        0.204432940075298892414161999234649, 0.209482141084727828012999174891714,
    ];

    private static readonly double[] Wg =
    [
        0.129484966168869693270611432679082, 0.279705391489276667901467771423780,
        0.381830050505118944950369775488975, 0.417959183673469387755102040816327,
    ];

    private static (double Result, double Error) Kronrod15(Func<double, double> f, double a, double b)
    {
        double c = (a + b) / 2, hl = (b - a) / 2;
        double fc = f(c);
        double resk = fc * Wgk[7], resg = fc * Wg[3];
        for (int j = 0; j < 3; j++)
        {
            int k = 2 * j + 1;
            double dx = hl * Xgk[k];
            double sum = f(c - dx) + f(c + dx);
            resg += Wg[j] * sum;
            resk += Wgk[k] * sum;
        }
        for (int j = 0; j < 4; j++)
        {
            int k = 2 * j;
            double dx = hl * Xgk[k];
            resk += Wgk[k] * (f(c - dx) + f(c + dx));
        }
        return (resk * hl, Math.Abs((resk - resg) * hl));
    }

    /// <summary>Globally adaptive Gauss–Kronrod (G7/K15) quadrature.</summary>
    public static (double Value, bool Converged) Integrate(Func<double, double> f, double a, double b, double relTol = 1e-10)
    {
        if (a == b) return (0, true);
        if (a > b)
        {
            var (v, ok) = Integrate(f, b, a, relTol);
            return (-v, ok);
        }

        var queue = new PriorityQueue<(double A, double B, double R, double E), double>();
        var (r0, e0) = Kronrod15(f, a, b);
        if (double.IsNaN(r0)) return (double.NaN, false);
        queue.Enqueue((a, b, r0, e0), -e0);
        double total = r0, err = e0;

        for (int i = 0; i < 4000 && err > Math.Max(relTol * Math.Abs(total), 1e-14); i++)
        {
            var seg = queue.Dequeue();
            double m = (seg.A + seg.B) / 2;
            if (m <= seg.A || m >= seg.B) { queue.Enqueue(seg, 0); break; }
            var (r1, e1) = Kronrod15(f, seg.A, m);
            var (r2, e2) = Kronrod15(f, m, seg.B);
            if (double.IsNaN(r1) || double.IsNaN(r2)) return (double.NaN, false);
            total += r1 + r2 - seg.R;
            err += e1 + e2 - seg.E;
            queue.Enqueue((seg.A, m, r1, e1), -e1);
            queue.Enqueue((m, seg.B, r2, e2), -e2);
        }

        // Re-add from scratch to shed accumulated round-off.
        double sum = 0, esum = 0;
        while (queue.TryDequeue(out var s, out _)) { sum += s.R; esum += s.E; }
        bool converged = double.IsFinite(sum) && esum <= Math.Max(1e-6 * Math.Abs(sum), 1e-9);
        return (sum, converged);
    }

    // ---------------------------------------------------------------- roots

    /// <summary>Brent's method on a bracket with fa·fb ≤ 0.</summary>
    public static double Brent(Func<double, double> f, double a, double b, double fa, double fb)
    {
        if (fa == 0) return a;
        if (fb == 0) return b;
        double c = b, fc = fb, d = b - a, e = d;
        double tol = 1e-15 * Math.Max(Math.Abs(a), Math.Abs(b)) + 1e-300;
        for (int iter = 0; iter < 300; iter++)
        {
            if ((fb > 0 && fc > 0) || (fb < 0 && fc < 0)) { c = a; fc = fa; e = d = b - a; }
            if (Math.Abs(fc) < Math.Abs(fb)) { a = b; b = c; c = a; fa = fb; fb = fc; fc = fa; }
            double tol1 = 2 * 2.2e-16 * Math.Abs(b) + 0.5 * tol;
            double xm = 0.5 * (c - b);
            if (Math.Abs(xm) <= tol1 || fb == 0) return b;
            if (Math.Abs(e) >= tol1 && Math.Abs(fa) > Math.Abs(fb))
            {
                double s = fb / fa, p, q;
                if (a == c) { p = 2 * xm * s; q = 1 - s; }
                else
                {
                    q = fa / fc;
                    double r = fb / fc;
                    p = s * (2 * xm * q * (q - r) - (b - a) * (r - 1));
                    q = (q - 1) * (r - 1) * (s - 1);
                }
                if (p > 0) q = -q;
                p = Math.Abs(p);
                double min1 = 3 * xm * q - Math.Abs(tol1 * q), min2 = Math.Abs(e * q);
                if (2 * p < Math.Min(min1, min2)) { e = d; d = p / q; }
                else { d = xm; e = d; }
            }
            else { d = xm; e = d; }
            a = b; fa = fb;
            b += Math.Abs(d) > tol1 ? d : (xm >= 0 ? tol1 : -tol1);
            fb = f(b);
            if (double.IsNaN(fb)) return double.NaN;
        }
        return b;
    }

    private static double[] Grid(double a, double b, int n)
    {
        var xs = new double[n + 1];
        for (int i = 0; i <= n; i++) xs[i] = a + (b - a) * i / n;
        return xs;
    }

    private static double Scale(double[] ys)
    {
        double m = 0;
        foreach (var y in ys) if (double.IsFinite(y)) m = Math.Max(m, Math.Abs(y));
        return Math.Max(m, 1);
    }

    /// <summary>All real zeros of f in [a, b], including double roots that only touch the axis.</summary>
    public static List<double> FindRoots(Func<double, double> f, double a, double b, int n = 600)
    {
        var xs = Grid(a, b, n);
        var ys = xs.Select(f).ToArray();
        double scale = Scale(ys);
        double accept = 1e-7 * scale;
        var roots = new List<double>();

        for (int i = 0; i <= n; i++)
        {
            if (ys[i] == 0) { roots.Add(xs[i]); continue; }
            if (i == n) break;
            double y0 = ys[i], y1 = ys[i + 1];
            if (double.IsFinite(y0) && double.IsFinite(y1) && y1 != 0 && Math.Sign(y0) != Math.Sign(y1))
            {
                double r = Brent(f, xs[i], xs[i + 1], y0, y1);
                if (double.IsFinite(r) && Math.Abs(f(r)) <= accept) roots.Add(r);   // rejects asymptotes like tan at π/2
            }
        }

        // Touching roots: local minima of |f| that reach zero (no sign change).
        for (int i = 1; i < n; i++)
        {
            double y = Math.Abs(ys[i]);
            if (!double.IsFinite(y) || y == 0) continue;
            if (!(y <= Math.Abs(ys[i - 1]) && y <= Math.Abs(ys[i + 1]))) continue;
            if (Math.Sign(ys[i - 1]) != Math.Sign(ys[i]) || Math.Sign(ys[i + 1]) != Math.Sign(ys[i])) continue;
            double m = RefineExtremum(f, xs[i - 1], xs[i + 1], max: ys[i] > 0 ? false : true);
            if (double.IsFinite(m) && Math.Abs(f(m)) <= 1e-10 * scale) roots.Add(m);
        }

        return Dedupe(roots, (b - a) * 1e-7);
    }

    private static List<double> Dedupe(List<double> xs, double eps)
    {
        xs.Sort();
        var res = new List<double>();
        foreach (var x in xs)
            if (res.Count == 0 || Math.Abs(x - res[^1]) > eps) res.Add(x);
        return res;
    }

    /// <summary>Root nearest <paramref name="guess"/>: secant/Newton steps, then an expanding bracket search.</summary>
    public static double Solve(Func<double, double> f, double guess, double lo = double.NegativeInfinity, double hi = double.PositiveInfinity)
    {
        if (double.IsFinite(lo) && double.IsFinite(hi))
        {
            var roots = FindRoots(f, lo, hi, 2000);
            return roots.Count == 0 ? double.NaN : roots.MinBy(r => Math.Abs(r - guess));
        }
        double span = Math.Max(1, Math.Abs(guess));
        for (int k = 0; k < 12; k++)
        {
            double w = span * Math.Pow(4, k) * 0.25;
            var roots = FindRoots(f, guess - w, guess + w, 400);
            if (roots.Count > 0) return roots.MinBy(r => Math.Abs(r - guess));
        }
        return double.NaN;
    }

    // ---------------------------------------------------------------- extrema

    public static double GoldenMin(Func<double, double> f, double a, double b)
    {
        double F(double x) { double y = f(x); return double.IsNaN(y) ? double.PositiveInfinity : y; }
        const double g = 0.6180339887498949;
        double c = b - g * (b - a), d = a + g * (b - a);
        double fc = F(c), fd = F(d);
        for (int i = 0; i < 200 && (b - a) > 1e-15 * (Math.Abs(a) + Math.Abs(b)) + 1e-300; i++)
        {
            if (fc < fd) { b = d; d = c; fd = fc; c = b - g * (b - a); fc = F(c); }
            else { a = c; c = d; fc = fd; d = a + g * (b - a); fd = F(d); }
        }
        return (a + b) / 2;
    }

    /// <summary>Locates an extremum inside [a, b] precisely: golden section, then polishes with f′ = 0.</summary>
    public static double RefineExtremum(Func<double, double> f, double a, double b, bool max)
    {
        double x = max ? GoldenMin(t => -f(t), a, b) : GoldenMin(f, a, b);
        double w = (b - a) / 4;
        double lo = Math.Max(a, x - w), hi = Math.Min(b, x + w);
        double dlo = Derivative(f, lo), dhi = Derivative(f, hi);
        if (double.IsFinite(dlo) && double.IsFinite(dhi) && Math.Sign(dlo) != Math.Sign(dhi))
        {
            double r = Brent(t => Derivative(f, t), lo, hi, dlo, dhi);
            if (double.IsFinite(r) && (max ? f(r) >= f(x) - 1e-12 * Math.Abs(f(x)) : f(r) <= f(x) + 1e-12 * Math.Abs(f(x))))
                return r;
        }
        return x;
    }

    /// <summary>Interior local minima (or maxima) of f in [a, b].</summary>
    public static List<double> FindExtrema(Func<double, double> f, double a, double b, bool max, int n = 600)
    {
        var xs = Grid(a, b, n);
        var ys = xs.Select(x => { double y = f(x); return max ? -y : y; }).ToArray();
        var res = new List<double>();
        for (int i = 1; i < n; i++)
        {
            if (!double.IsFinite(ys[i - 1]) || !double.IsFinite(ys[i]) || !double.IsFinite(ys[i + 1])) continue;
            if (ys[i] <= ys[i - 1] && ys[i] < ys[i + 1] || ys[i] < ys[i - 1] && ys[i] <= ys[i + 1])
            {
                double x = RefineExtremum(f, xs[i - 1], xs[i + 1], max);
                if (double.IsFinite(f(x))) res.Add(x);
            }
        }
        return Dedupe(res, (b - a) * 1e-7);
    }

    /// <summary>x of the absolute minimum (or maximum) on [a, b], endpoints included.</summary>
    public static double GlobalExtremum(Func<double, double> f, double a, double b, bool max)
    {
        var cands = FindExtrema(f, a, b, max);
        cands.Add(a);
        cands.Add(b);
        double best = double.NaN, bestY = double.NaN;
        foreach (var x in cands)
        {
            double y = f(x);
            if (!double.IsFinite(y)) continue;
            if (double.IsNaN(bestY) || (max ? y > bestY : y < bestY)) { best = x; bestY = y; }
        }
        return best;
    }

    /// <summary>Points where f″ changes sign (and f is defined).</summary>
    public static List<double> FindInflections(Func<double, double> f, double a, double b, int n = 600)
    {
        double h = (b - a) * 1e-4;
        double g(double x) => SecondDerivative(f, x, h);
        var xs = Grid(a, b, n);
        var ys = xs.Select(g).ToArray();
        double scale = Scale(ys);
        var res = new List<double>();
        for (int i = 0; i < n; i++)
        {
            double y0 = ys[i], y1 = ys[i + 1];
            if (!double.IsFinite(y0) || !double.IsFinite(y1) || Math.Sign(y0) == Math.Sign(y1)) continue;
            if (Math.Abs(y0) < 1e-7 * scale && Math.Abs(y1) < 1e-7 * scale) continue;   // f″ ≈ 0 throughout (a line): noise
            double r = Brent(g, xs[i], xs[i + 1], y0, y1);
            if (double.IsFinite(r) && double.IsFinite(f(r)) && Math.Abs(g(r)) < 1e-2 * scale) res.Add(r);
        }
        return Dedupe(res, (b - a) * 1e-6);
    }

    // ---------------------------------------------------------------- fractions

    /// <summary>Best fraction n/d (d ≤ maxDen) equal to x within display precision.</summary>
    public static bool TryFraction(double x, out long num, out long den, long maxDen = 10000)
    {
        num = 0; den = 1;
        if (!double.IsFinite(x) || Math.Abs(x) > 1e12) return false;
        int sign = Math.Sign(x);
        x = Math.Abs(x);
        long h0 = 0, h1 = 1, k0 = 1, k1 = 0;
        double r = x;
        for (int i = 0; i < 64; i++)
        {
            double fl = Math.Floor(r);
            if (fl > 1e12) break;
            long ai = (long)fl;
            long h2 = ai * h1 + h0, k2 = ai * k1 + k0;
            if (k2 > maxDen) break;
            (h0, h1, k0, k1) = (h1, h2, k1, k2);
            if (Math.Abs(x - (double)h1 / k1) <= 1e-11 * Math.Max(1, x))
            {
                num = sign * h1;
                den = k1;
                return true;
            }
            double frac = r - fl;
            if (frac < 1e-15) break;
            r = 1 / frac;
        }
        return false;
    }
}
