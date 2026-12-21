using System.Globalization;

namespace Tangent.Engine;

public enum Notation { Normal, Sci, Eng }

/// <summary>Formats results like a handheld: 10 significant digits, "ᴇ" for powers of ten.</summary>
public static class NumberFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <param name="fix">Digits after the decimal point, or -1 for Float.</param>
    /// <param name="sig">Significant digits shown in Float mode.</param>
    public static string Format(double v, Notation notation = Notation.Normal, int fix = -1, int sig = 10)
    {
        if (double.IsNaN(v)) return "undef";
        if (double.IsPositiveInfinity(v)) return "∞";
        if (double.IsNegativeInfinity(v)) return "-∞";
        if (v == 0) v = 0;

        if (notation == Notation.Normal && fix >= 0)
        {
            double av = Math.Abs(v);
            double rounded = Math.Round(av, fix, MidpointRounding.AwayFromZero);
            if (av < 1e10 && (rounded != 0 || av == 0))
                return (v < 0 && rounded != 0 ? "-" : "") + rounded.ToString("F" + fix, Inv);
            return Sci(v, fix + 1, padded: true);
        }

        var (digits, exp, neg) = Decompose(v, fix >= 0 ? fix + 1 : sig);
        switch (notation)
        {
            case Notation.Normal:
                if (exp >= -3 && exp < 10) return (neg ? "-" : "") + Fixed(digits.TrimEnd('0'), exp);
                return Sci(v, sig, padded: false);
            case Notation.Sci:
                return Sci(v, fix >= 0 ? fix + 1 : sig, padded: fix >= 0);
            default:
            {
                int e3 = (int)Math.Floor(exp / 3.0) * 3;
                int lead = exp - e3 + 1;
                string d = fix >= 0 ? digits : digits.TrimEnd('0');
                if (d.Length < lead) d = d.PadRight(lead, '0');
                string m = d[..lead] + (d.Length > lead ? "." + d[lead..] : "");
                return (neg ? "-" : "") + m + (e3 != 0 ? "ᴇ" + e3.ToString(Inv) : "");
            }
        }
    }

    /// <summary>Exactly <paramref name="sig"/> rounded significant digits and the decimal exponent.</summary>
    private static (string Digits, int Exp, bool Neg) Decompose(double v, int sig)
    {
        if (v == 0) return (new string('0', sig), 0, false);
        string s = Math.Abs(v).ToString("E" + (sig - 1), Inv);   // "1.234500000E+003"
        int e = s.IndexOf('E');
        string digits = s[..e].Replace(".", "");
        int exp = int.Parse(s[(e + 1)..], Inv);
        return (digits, exp, v < 0);
    }

    private static string Fixed(string digits, int exp)
    {
        if (digits.Length == 0) digits = "0";
        if (exp >= 0)
        {
            if (digits.Length <= exp + 1) return digits + new string('0', exp + 1 - digits.Length);
            return digits[..(exp + 1)] + "." + digits[(exp + 1)..];
        }
        return "0." + new string('0', -exp - 1) + digits;
    }

    private static string Sci(double v, int sig, bool padded)
    {
        var (digits, exp, neg) = Decompose(v, Math.Max(1, sig));
        string rest = padded ? digits[1..] : digits[1..].TrimEnd('0');
        return (neg ? "-" : "") + digits[0] + (rest.Length > 0 ? "." + rest : "") + "ᴇ" + exp.ToString(Inv);
    }

    /// <summary>Shortest form that fits in <paramref name="maxChars"/> (for table cells and coordinates).</summary>
    public static string Fit(double v, int maxChars, Notation notation = Notation.Normal, int fix = -1)
    {
        for (int sig = 10; sig >= 2; sig--)
        {
            string s = Format(v, notation, fix, sig);
            if (s.Length <= maxChars) return s;
            if (fix >= 0) fix = Math.Max(0, fix - 1);
        }
        return Format(v, Notation.Sci, -1, 2);
    }

    /// <summary>"3/4", "-7/2" or "5"; null when x is not a reasonable fraction.</summary>
    public static string? Fraction(double x)
    {
        if (!Numerics.TryFraction(x, out long n, out long d)) return null;
        return d == 1 ? n.ToString(Inv) : $"{n.ToString(Inv)}/{d.ToString(Inv)}";
    }
}
