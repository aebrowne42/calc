using System.Globalization;
using System.Windows;
using Tangent.Core;
using Tangent.Engine;

namespace Tangent.Views;

/// <summary>TABLE: X and each active Yn, stepping by ΔTbl from TblStart. Scrolls forever in both directions.</summary>
public sealed class TableView(Calculator c) : View(c)
{
    private long _top;
    private int _row, _col, _colScroll;
    private int _visibleRows = 8, _visibleCols = 3;

    public override string Title => "TABLE";

    public void ResetPosition()
    {
        _top = 0;
        _row = 0;
    }

    private List<int> Columns()
    {
        var res = new List<int>();
        for (int i = 0; i < 10; i++)
            if (C.S.Y[i].Enabled && !C.S.Y[i].IsEmpty) res.Add(i);
        return res;
    }

    private double XAt(long k)
    {
        double v = C.V("TblStart") + k * C.V("ΔTbl");
        return double.Parse(v.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private string Cell(int fi, double x, out double value)
    {
        value = double.NaN;
        var node = C.S.Y[fi].Parsed;
        if (node is null) return "ERROR";
        try
        {
            value = EvalStrict(node, x);
            return C.FmtFit(value, 9);
        }
        catch (CalcError) { return "undef"; }
    }

    private double EvalStrict(Node node, double x)
    {
        double v = C.Env.Compile(node, "X", lenient: false)(x);
        if (double.IsNaN(v)) throw new CalcError(ErrorKind.Domain);
        if (double.IsInfinity(v)) throw new CalcError(ErrorKind.Overflow);
        return v;
    }

    public override bool Handle(KeyAction a)
    {
        int cols = Columns().Count + 1;
        switch (a.Cmd)
        {
            case Cmd.Up:
                if (_row > 0) _row--; else _top--;
                return true;
            case Cmd.Down:
                if (_row < _visibleRows - 1) _row++; else _top++;
                return true;
            case Cmd.Left:
                _col = Math.Max(0, _col - 1);
                return true;
            case Cmd.Right:
                _col = Math.Min(cols - 1, _col + 1);
                return true;
            case Cmd.Enter:
                return true;
            default:
                return false;
        }
    }

    public override void Render(Gfx g, Rect r)
    {
        var cols = Columns();
        _col = Math.Clamp(_col, 0, cols.Count);
        double pad = Math.Round(g.Fs * 0.5);
        double headerH = g.LineH * 1.1, footerH = g.LineH * 1.2;
        double colW = Math.Max(g.Width("-0.00000000") + 16, (r.Width - 2 * pad) / Math.Min(cols.Count + 1, 5));
        _visibleCols = Math.Max(1, (int)((r.Width - 2 * pad) / colW) - 1);
        colW = (r.Width - 2 * pad) / (Math.Min(cols.Count, _visibleCols) + 1);

        if (_col > 0)
        {
            if (_col - 1 < _colScroll) _colScroll = _col - 1;
            if (_col - 1 >= _colScroll + _visibleCols) _colScroll = _col - _visibleCols;
        }
        _colScroll = Math.Clamp(_colScroll, 0, Math.Max(0, cols.Count - _visibleCols));

        _visibleRows = Math.Max(1, (int)((r.Height - headerH - footerH - pad) / g.LineH));
        _row = Math.Min(_row, _visibleRows - 1);

        double top = r.Top + pad / 2;
        var shown = cols.Skip(_colScroll).Take(_visibleCols).ToList();

        // Header
        double x = r.Left + pad;
        g.Fill(new Rect(r.Left, top, r.Width, headerH), g.T.StatusBg);
        g.TextLine("X", x + 10, top + (headerH - g.LineH) / 2, g.T.Text, bold: true);
        for (int i = 0; i < shown.Count; i++)
            g.TextLine(YEditorView.Name(shown[i]), x + colW * (i + 1) + 10, top + (headerH - g.LineH) / 2, g.T.FuncBrush(shown[i]), bold: true);
        if (_colScroll > 0) g.TextLine("◂", r.Left + 2, top + (headerH - g.LineH) / 2, g.T.Dim);
        if (_colScroll + _visibleCols < cols.Count) g.TextLine("▸", r.Right - g.CharW('▸') - 2, top + (headerH - g.LineH) / 2, g.T.Dim);

        // Body
        double y = top + headerH;
        string footer = "";
        for (int row = 0; row < _visibleRows; row++, y += g.LineH)
        {
            double xv = XAt(_top + row);
            if (row % 2 == 1) g.Fill(new Rect(r.Left, y, r.Width, g.LineH), g.T.StatusBg);
            for (int ci = 0; ci <= shown.Count; ci++)
            {
                int absCol = ci == 0 ? 0 : ci + _colScroll;
                string text;
                double value;
                if (ci == 0) { value = xv; text = C.FmtFit(xv, 9); }
                else text = Cell(shown[ci - 1], xv, out value);

                double cx = r.Left + pad + colW * ci;
                bool sel = row == _row && absCol == _col;
                if (sel)
                {
                    g.RoundRect(new Rect(cx + 2, y + 1, colW - 4, g.LineH - 2), g.T.SelBg, null, 4);
                    string name = ci == 0 ? "X" : YEditorView.Name(shown[ci - 1]);
                    footer = name + "=" + (double.IsNaN(value) ? text : C.Fmt(value));
                }
                double w = g.Width(text);
                g.TextLine(text, cx + colW - w - 10, y, sel ? g.T.SelText : (text is "undef" or "ERROR" ? g.T.Dim : g.T.Text));
            }
        }

        // Column separators
        var pen = new System.Windows.Media.Pen(g.T.Grid, 1);
        for (int ci = 1; ci <= shown.Count; ci++)
        {
            double sx = Math.Round(r.Left + pad + colW * ci) + 0.5;
            g.Dc.DrawLine(pen, new Point(sx, top), new Point(sx, y));
        }

        if (cols.Count == 0) footer = "Turn on a function in Y= to fill the table";
        g.TextLine(footer, r.Left + pad + 4, r.Bottom - footerH + (footerH - g.LineH) / 2, g.T.Text);
    }
}
