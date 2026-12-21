using System.Windows;
using System.Windows.Media;
using Tangent.Core;

namespace Tangent.Views;

/// <summary>The Y= editor: ten functions, each with an on/off "=" and a line style.</summary>
public sealed class YEditorView : View
{
    private enum Focus { Style, Equals, Expr }

    private readonly LineEditor[] _eds = [.. Enumerable.Range(0, 10).Select(_ => new LineEditor())];
    private int _row;
    private Focus _focus = Focus.Expr;
    private int _scroll;

    public YEditorView(Calculator c) : base(c) { }

    public override string Title => "Y=";
    public override bool AcceptsText => true;

    public static string Name(int i) => i == 9 ? "Y0" : "Y" + (i + 1);

    public override void OnShow()
    {
        for (int i = 0; i < 10; i++)
        {
            var tokens = C.S.Y[i].Tokens;
            if (!_eds[i].Tokens.SequenceEqual(tokens)) _eds[i].SetTokens(tokens);
        }
    }

    private LineEditor Ed => _eds[_row];

    private void Sync()
    {
        C.S.Y[_row].Tokens = [.. Ed.Tokens];
        C.Touch();
    }

    public override bool Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Text:
                _focus = Focus.Expr;
                Ed.Insert(a.Text!);
                Sync();
                return true;
            case Cmd.Up:
                if (_row > 0) { _row--; Ed.ToEnd(); _focus = Focus.Expr; }
                return true;
            case Cmd.Down:
            case Cmd.Enter when _focus == Focus.Expr:
                if (_row < 9) { _row++; Ed.ToEnd(); _focus = Focus.Expr; }
                return true;
            case Cmd.Enter:
                if (_focus == Focus.Equals) C.S.Y[_row].Enabled = !C.S.Y[_row].Enabled;
                else C.S.Y[_row].Style = (LineStyle)(((int)C.S.Y[_row].Style + 1) % 5);
                C.Touch();
                return true;
            case Cmd.Left:
                if (_focus == Focus.Expr && Ed.Cursor > 0) Ed.Left();
                else if (_focus == Focus.Expr) _focus = Focus.Equals;
                else _focus = Focus.Style;
                return true;
            case Cmd.Right:
                if (_focus == Focus.Style) _focus = Focus.Equals;
                else if (_focus == Focus.Equals) { _focus = Focus.Expr; Ed.ToStart(); }
                else Ed.Right();
                return true;
            case Cmd.Clear:
                Ed.Clear();
                _focus = Focus.Expr;
                Sync();
                return true;
            default:
                if (Ed.HandleEditKey(a))
                {
                    _focus = Focus.Expr;
                    Sync();
                    return true;
                }
                return false;
        }
    }

    public override void Render(Gfx g, Rect r)
    {
        double pad = Math.Round(g.Fs * 0.6);
        double styleW = g.Fs * 1.5;
        double labelW = g.Width("Y0=") + 6;
        double exprX = r.Left + pad + styleW + labelW + 8;
        double exprW = r.Right - pad - exprX - g.Fs;

        var heights = _eds.Select(e => EditorHeight(g, e, exprW)).ToArray();

        // Scroll so the current row is fully visible.
        _scroll = Math.Min(_scroll, _row);
        while (true)
        {
            double h = 0;
            for (int i = _scroll; i <= _row; i++) h += heights[i];
            if (h <= r.Height - pad || _scroll == _row) break;
            _scroll++;
        }

        double y = r.Top + pad / 2;
        for (int i = _scroll; i < 10 && y < r.Bottom; i++)
        {
            var slot = C.S.Y[i];
            bool cur = i == _row;
            var color = g.T.FuncBrush(i);

            // Style icon
            var iconR = new Rect(r.Left + pad, y + g.LineH * 0.2, styleW - 6, g.LineH * 0.6);
            DrawStyleIcon(g, iconR, slot.Style, color);
            if (cur && _focus == Focus.Style && C.CursorOn)
                g.RoundRect(Rect.Inflate(iconR, 3, 3), null, g.T.Accent, 3, 2);

            // "Y1=" with the "=" lit when the function is on
            double lx = r.Left + pad + styleW;
            double nameW = g.TextLine(Name(i), lx, y, color, bold: true);
            var eqR = new Rect(lx + nameW + 1, y + 4, g.CharW('=') + 2, g.LineH - 8);
            if (slot.Enabled) g.RoundRect(eqR, color, null, 3);
            g.TextLine("=", lx + nameW + 2, y, slot.Enabled ? g.T.SelText : g.T.Dim, bold: true);
            if (cur && _focus == Focus.Equals && C.CursorOn)
                g.RoundRect(Rect.Inflate(eqR, 2, 2), null, g.T.Accent, 3, 2);

            DrawEditor(g, _eds[i], exprX, y, exprW, cur && _focus == Focus.Expr);

            if (slot.HasError)
                g.TextLine("!", r.Right - pad - g.CharW('!'), y, g.T.Error, bold: true);

            y += heights[i];
        }
    }

    public static void DrawStyleIcon(Gfx g, Rect r, LineStyle style, Brush color)
    {
        double midY = r.Top + r.Height / 2;
        var dc = g.Dc;
        switch (style)
        {
            case LineStyle.Line:
                dc.DrawLine(new Pen(color, 2), new Point(r.Left, r.Bottom), new Point(r.Right, r.Top));
                break;
            case LineStyle.Thick:
                dc.DrawLine(new Pen(color, 4.5), new Point(r.Left, r.Bottom), new Point(r.Right, r.Top));
                break;
            case LineStyle.Dotted:
                dc.DrawLine(new Pen(color, 2.5) { DashStyle = new DashStyle([0.5, 2], 0), DashCap = PenLineCap.Round },
                    new Point(r.Left, r.Bottom), new Point(r.Right, r.Top));
                break;
            case LineStyle.ShadeAbove:
            case LineStyle.ShadeBelow:
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    double edge = style == LineStyle.ShadeAbove ? r.Top : r.Bottom;
                    ctx.BeginFigure(new Point(r.Left, edge), true, true);
                    ctx.LineTo(new Point(r.Left, midY + r.Height / 4), false, false);
                    ctx.LineTo(new Point(r.Right, midY - r.Height / 4), false, false);
                    ctx.LineTo(new Point(r.Right, edge), false, false);
                }
                var fill = color.Clone();
                fill.Opacity = 0.35;
                dc.DrawGeometry(fill, null, geo);
                dc.DrawLine(new Pen(color, 2), new Point(r.Left, midY + r.Height / 4), new Point(r.Right, midY - r.Height / 4));
                break;
            }
        }
    }
}
