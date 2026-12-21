using System.Windows;
using Tangent.Core;

namespace Tangent.Views;

public sealed record OptionRow(string[] Choices, Func<int> Get, Action<int> Set);

/// <summary>MODE and FORMAT: rows of choices; arrows move, ENTER picks.</summary>
public sealed class OptionsView(Calculator c, string title, OptionRow[] rows) : View(c)
{
    private int _row, _col;

    public override string Title => title;

    public override void OnShow() => _col = rows[_row].Get();

    public override bool Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Up: _row = (_row + rows.Length - 1) % rows.Length; _col = rows[_row].Get(); return true;
            case Cmd.Down: _row = (_row + 1) % rows.Length; _col = rows[_row].Get(); return true;
            case Cmd.Left: _col = Math.Max(0, _col - 1); return true;
            case Cmd.Right: _col = Math.Min(rows[_row].Choices.Length - 1, _col + 1); return true;
            case Cmd.Enter:
                rows[_row].Set(_col);
                C.ApplySettings();
                C.Touch();
                return true;
            default:
                return false;
        }
    }

    public override void Render(Gfx g, Rect r)
    {
        double pad = Math.Round(g.Fs * 0.6);
        double y = r.Top + pad / 2;
        g.TextLine(title, r.Left + pad, y, g.T.Accent, bold: true);
        y += g.LineH * 1.15;
        double gap = g.CharW(' ') * 1.4;
        for (int i = 0; i < rows.Length && y < r.Bottom; i++, y += g.LineH * 1.15)
        {
            double x = r.Left + pad * 2;
            int chosen = rows[i].Get();
            for (int j = 0; j < rows[i].Choices.Length; j++)
            {
                string s = rows[i].Choices[j];
                double w = g.Width(s);
                if (x + w > r.Right - pad && x > r.Left + pad * 2)
                {
                    x = r.Left + pad * 2;
                    y += g.LineH;
                }
                var box = new Rect(x - 4, y + 2, w + 8, g.LineH - 4);
                if (j == chosen) g.RoundRect(box, g.T.SelBg, null, 4);
                if (i == _row && j == _col && C.CursorOn) g.RoundRect(Rect.Inflate(box, 1.5, 1.5), null, g.T.Accent, 5, 2);
                g.TextLine(s, x, y, j == chosen ? g.T.SelText : g.T.Text);
                x += w + gap + 8;
            }
        }
    }
}
