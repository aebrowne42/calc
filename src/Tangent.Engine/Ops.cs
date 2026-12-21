namespace Tangent.Engine;

/// <summary>Real-mode arithmetic with handheld-style error reporting.</summary>
internal static class Ops
{
    public static double Overflow(EvalContext c, double v, int pos) =>
        double.IsInfinity(v) ? c.Fail(ErrorKind.Overflow, pos) : v;

    public static bool Close(double a, double b) =>
        a == b || Math.Abs(a - b) <= 1e-12 * Math.Max(Math.Abs(a), Math.Abs(b));

    static double ToRad(EvalContext c, double x) => c.Env.Degrees ? x * Math.PI / 180 : x;
    static double FromRad(EvalContext c, double x) => c.Env.Degrees ? x * 180 / Math.PI : x;

    /// <summary>sin(π) should be 0, not 1.2ᴇ-16.</summary>
    static double Snap(double r, double arg) => Math.Abs(r) < 1e-15 && Math.Abs(arg) > 1e-3 ? 0 : r;

    static bool IsInt(double x) => x == Math.Floor(x) && !double.IsInfinity(x);

    public static double Pow(EvalContext c, double a, double b, int pos)
    {
        if (a == 0)
        {
            if (b == 0) return c.Fail(ErrorKind.Domain, pos);
            if (b < 0) return c.Fail(ErrorKind.DivideByZero, pos);
            return 0;
        }
        if (a < 0 && !IsInt(b))
        {
            // (-8)^(1/3) = -2: real when the exponent is a fraction with an odd denominator.
            if (!TryRational(b, out long p, out long q) || q % 2 == 0) return c.Fail(ErrorKind.NonReal, pos);
            double mag = Math.Pow(-a, b);
            return Overflow(c, p % 2 == 0 ? mag : -mag, pos);
        }
        return Overflow(c, Math.Pow(a, b), pos);
    }

    /// <summary>x-th root of y.</summary>
    public static double Root(EvalContext c, double y, double x, int pos)
    {
        if (x == 0) return c.Fail(ErrorKind.Domain, pos);
        if (y < 0)
        {
            if (IsInt(x) && Math.Abs(x) % 2 == 1) return -Math.Pow(-y, 1 / x);
            return c.Fail(ErrorKind.NonReal, pos);
        }
        return Pow(c, y, 1 / x, pos);
    }

    static bool TryRational(double x, out long p, out long q)
    {
        for (q = 1; q <= 99; q++)
        {
            double n = x * q;
            if (Math.Abs(n - Math.Round(n)) < 1e-9 * Math.Max(1, Math.Abs(n)))
            {
                p = (long)Math.Round(n);
                return true;
            }
        }
        p = 0;
        return false;
    }

    public static double Factorial(EvalContext c, double x, int pos)
    {
        if (IsInt(x))
        {
            if (x < 0) return c.Fail(ErrorKind.Domain, pos);
            if (x > 170) return c.Fail(ErrorKind.Overflow, pos);
            double r = 1;
            for (int i = 2; i <= (int)x; i++) r *= i;
            return r;
        }
        if (x < 0 && IsInt(x)) return c.Fail(ErrorKind.Domain, pos);
        return Overflow(c, Gamma(x + 1), pos);
    }

    /// <summary>Lanczos approximation (g=7, n=9).</summary>
    public static double Gamma(double x)
    {
        if (x < 0.5) return Math.PI / (Math.Sin(Math.PI * x) * Gamma(1 - x));
        ReadOnlySpan<double> g =
        [
            0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313,
            -176.61502916214059, 12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6,
            1.5056327351493116e-7,
        ];
        x -= 1;
        double a = g[0];
        double t = x + 7.5;
        for (int i = 1; i < 9; i++) a += g[i] / (x + i);
        return Math.Sqrt(2 * Math.PI) * Math.Pow(t, x + 0.5) * Math.Exp(-t) * a;
    }

    public static double Perm(EvalContext c, double n, double r, int pos, bool choose)
    {
        if (!IsInt(n) || !IsInt(r) || n < 0 || r < 0) return c.Fail(ErrorKind.Domain, pos);
        if (r > n) return 0;
        double result = 1;
        if (choose)
        {
            r = Math.Min(r, n - r);
            for (int i = 1; i <= (int)r; i++) result = result * (n - r + i) / i;
            return Overflow(c, Math.Round(result), pos);
        }
        for (int i = 0; i < (int)r; i++) result *= n - i;
        return Overflow(c, result, pos);
    }

    static double Gcd(double a, double b)
    {
        a = Math.Abs(a); b = Math.Abs(b);
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    public static double Call(EvalContext c, string name, ReadOnlySpan<double> a, int pos)
    {
        double x = a.Length > 0 ? a[0] : 0;
        double r;
        switch (name)
        {
            case "sin": r = Snap(Math.Sin(ToRad(c, x)), x); break;
            case "cos": r = Snap(Math.Cos(ToRad(c, x)), x); break;
            case "tan":
            {
                double t = ToRad(c, x);
                if (Snap(Math.Cos(t), x) == 0) return c.Fail(ErrorKind.Domain, pos);
                r = Snap(Math.Tan(t), x);
                break;
            }
            case "sec":
            {
                double cs = Snap(Math.Cos(ToRad(c, x)), x);
                if (cs == 0) return c.Fail(ErrorKind.Domain, pos);
                r = 1 / cs;
                break;
            }
            case "csc":
            {
                double sn = Snap(Math.Sin(ToRad(c, x)), x);
                if (sn == 0) return c.Fail(ErrorKind.Domain, pos);
                r = 1 / sn;
                break;
            }
            case "cot":
            {
                double t = ToRad(c, x);
                double sn = Snap(Math.Sin(t), x);
                if (sn == 0) return c.Fail(ErrorKind.Domain, pos);
                r = Snap(Math.Cos(t), x) / sn;
                break;
            }
            case "asin":
                if (Math.Abs(x) > 1) return c.Fail(ErrorKind.Domain, pos);
                r = FromRad(c, Math.Asin(x)); break;
            case "acos":
                if (Math.Abs(x) > 1) return c.Fail(ErrorKind.Domain, pos);
                r = FromRad(c, Math.Acos(x)); break;
            case "atan": r = FromRad(c, Math.Atan(x)); break;
            case "sinh": r = Math.Sinh(x); break;
            case "cosh": r = Math.Cosh(x); break;
            case "tanh": r = Math.Tanh(x); break;
            case "asinh": r = Math.Asinh(x); break;
            case "acosh":
                if (x < 1) return c.Fail(ErrorKind.Domain, pos);
                r = Math.Acosh(x); break;
            case "atanh":
                if (Math.Abs(x) >= 1) return c.Fail(ErrorKind.Domain, pos);
                r = Math.Atanh(x); break;
            case "ln":
                if (x < 0) return c.Fail(ErrorKind.NonReal, pos);
                if (x == 0) return c.Fail(ErrorKind.Domain, pos);
                r = Math.Log(x); break;
            case "log":
            case "logBASE":
            {
                if (x < 0) return c.Fail(ErrorKind.NonReal, pos);
                if (x == 0) return c.Fail(ErrorKind.Domain, pos);
                if (a.Length > 1)
                {
                    double b = a[1];
                    if (b <= 0 || b == 1) return c.Fail(ErrorKind.Domain, pos);
                    r = Math.Log(x) / Math.Log(b);
                }
                else r = Math.Log10(x);
                break;
            }
            case "exp": r = Math.Exp(x); break;
            case "sqrt":
                if (x < 0) return c.Fail(ErrorKind.NonReal, pos);
                r = Math.Sqrt(x); break;
            case "cbrt": r = Math.Cbrt(x); break;
            case "abs": r = Math.Abs(x); break;
            case "int":
            case "floor": r = Math.Floor(x); break;
            case "ceiling": r = Math.Ceiling(x); break;
            case "iPart": r = Math.Truncate(x); break;
            case "fPart": r = x - Math.Truncate(x); break;
            case "round":
            {
                int digits = a.Length > 1 ? (int)a[1] : 9;
                if (digits < 0 || digits > 9) return c.Fail(ErrorKind.Domain, pos);
                r = Math.Round(x, digits, MidpointRounding.AwayFromZero);
                break;
            }
            case "min":
            {
                r = x;
                for (int i = 1; i < a.Length; i++) r = Math.Min(r, a[i]);
                break;
            }
            case "max":
            {
                r = x;
                for (int i = 1; i < a.Length; i++) r = Math.Max(r, a[i]);
                break;
            }
            case "gcd":
            case "lcm":
            {
                if (!IsInt(a[0]) || !IsInt(a[1])) return c.Fail(ErrorKind.Domain, pos);
                double g = Gcd(a[0], a[1]);
                r = name == "gcd" ? g : (g == 0 ? 0 : Math.Abs(a[0] * a[1]) / g);
                break;
            }
            case "remainder":
                if (a[1] == 0) return c.Fail(ErrorKind.DivideByZero, pos);
                r = a[0] - a[1] * Math.Floor(a[0] / a[1]);
                break;
            case "randInt":
            {
                double lo = Math.Ceiling(Math.Min(a[0], a[1])), hi = Math.Floor(Math.Max(a[0], a[1]));
                if (hi < lo) return c.Fail(ErrorKind.Domain, pos);
                r = lo + Math.Floor(c.Env.Random.NextDouble() * (hi - lo + 1));
                break;
            }
            case "not": r = x == 0 ? 1 : 0; break;
            default: return c.Fail(ErrorKind.Syntax, pos);
        }
        if (double.IsNaN(r)) return c.Fail(ErrorKind.Domain, pos);
        return Overflow(c, r, pos);
    }
}
