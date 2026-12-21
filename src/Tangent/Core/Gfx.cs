using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Tangent.Core;

/// <summary>Drawing helpers for the calculator screen: text, wrapping, the blinking cursor.</summary>
public sealed class Gfx
{
    public DrawingContext Dc { get; }
    public Theme T { get; }
    public double Dpi { get; }
    public double Fs { get; }
    public double LineH => Math.Round(Fs * 1.38);

    private static readonly Typeface Mono = new(new FontFamily("Cascadia Mono, Consolas, Segoe UI Symbol"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface MonoBold = new(new FontFamily("Cascadia Mono, Consolas, Segoe UI Symbol"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Ui = new(new FontFamily("Segoe UI Variable Text, Segoe UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface UiBold = new(new FontFamily("Segoe UI Variable Text, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Dictionary<(char, double), double> CharWidths = new();

    public Gfx(DrawingContext dc, Theme t, double dpi, double fs)
    {
        Dc = dc;
        T = t;
        Dpi = dpi;
        Fs = fs;
    }

    public FormattedText Make(string s, Brush b, double? size = null, bool mono = true, bool bold = false)
    {
        var tf = mono ? (bold ? MonoBold : Mono) : (bold ? UiBold : Ui);
        return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size ?? Fs, b, Dpi);
    }

    public double Width(string s, double? size = null, bool mono = true, bool bold = false) =>
        Make(s, Brushes.Black, size, mono, bold).WidthIncludingTrailingWhitespace;

    /// <summary>Draws text with its top-left at (x, y); returns the width drawn.</summary>
    public double Text(string s, double x, double y, Brush b, double? size = null, bool mono = true, bool bold = false)
    {
        var ft = Make(s, b, size, mono, bold);
        Dc.DrawText(ft, new Point(x, y));
        return ft.WidthIncludingTrailingWhitespace;
    }

    /// <summary>Text vertically centred on a line of height LineH.</summary>
    public double TextLine(string s, double x, double lineTop, Brush b, double? size = null, bool mono = true, bool bold = false)
    {
        var ft = Make(s, b, size, mono, bold);
        Dc.DrawText(ft, new Point(x, lineTop + (LineH - ft.Height) / 2));
        return ft.WidthIncludingTrailingWhitespace;
    }

    public double CharW(char c)
    {
        if (!CharWidths.TryGetValue((c, Fs), out var w))
        {
            w = Width(c.ToString());
            CharWidths[(c, Fs)] = w;
        }
        return w;
    }

    public double StrW(string s, int start, int len)
    {
        double w = 0;
        for (int i = start; i < start + len; i++) w += CharW(s[i]);
        return w;
    }

    /// <summary>Breaks s into rows no wider than width. Always returns at least one row.</summary>
    public List<(int Start, int Len)> Wrap(string s, double width)
    {
        var rows = new List<(int, int)>();
        int start = 0;
        double w = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double cw = CharW(s[i]);
            if (w + cw > width && i > start)
            {
                rows.Add((start, i - start));
                start = i;
                w = 0;
            }
            w += cw;
        }
        rows.Add((start, s.Length - start));
        return rows;
    }

    public void Fill(Rect r, Brush b) => Dc.DrawRectangle(b, null, r);

    public void RoundRect(Rect r, Brush? fill, Brush? stroke, double radius, double thickness = 1) =>
        Dc.DrawRoundedRectangle(fill, stroke is null ? null : new Pen(stroke, thickness), r, radius, radius);

    /// <summary>The cursor: a bar normally, a block showing ↑ or A when 2nd / ALPHA is pending.</summary>
    public void Caret(double x, double lineTop, CursorKind kind)
    {
        double h = LineH * 0.78, top = lineTop + (LineH - h) / 2;
        if (kind == CursorKind.Bar)
        {
            Fill(new Rect(x, top, Math.Max(2, Fs / 9), h), T.Accent);
            return;
        }
        double w = CharW('M');
        Fill(new Rect(x, top, w, h), T.Accent);
        string glyph = kind == CursorKind.Second ? "↑" : "A";
        var ft = Make(glyph, T.SelText, Fs * 0.8, bold: true);
        Dc.DrawText(ft, new Point(x + (w - ft.Width) / 2, top + (h - ft.Height) / 2));
    }
}

public enum CursorKind { Bar, Second, Alpha }
