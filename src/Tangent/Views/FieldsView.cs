using System.Windows;
using Tangent.Core;
using Tangent.Engine;

namespace Tangent.Views;

/// <summary>A list of named numeric settings (WINDOW, TBLSET). Each value may be typed as an expression (e.g. 2π).</summary>
public sealed class FieldsView(Calculator c, string title, string[] vars, Action? onCommit = null) : View(c)
{
    private readonly LineEditor _ed = new();
    private int _idx;
    private bool _fresh = true;      // the first key typed replaces the old value

    public override string Title => title;
    public override bool AcceptsText => true;

    public override void OnShow() => Load();

    public override void OnHide()
    {
        try { CommitOrThrow(); }
        catch (CalcError) { }
    }

    private void Load()
    {
        _ed.SetText(C.Fmt(C.V(vars[_idx])));
        _fresh = true;
    }

    private void CommitOrThrow()
    {
        string name = vars[_idx];
        string text = _ed.Text;
        if (text == C.Fmt(C.V(name))) return;
        double v = C.Env.Evaluate(text);
        if (name == "Xres") v = Math.Clamp(Math.Round(v), 1, 8);
        if (name == "ΔTbl" && v == 0) throw new CalcError(ErrorKind.Domain);
        if (name is "Xscl" or "Yscl") v = Math.Abs(v);
        C.SetV(name, v);
        onCommit?.Invoke();
    }

    private bool Commit()
    {
        try
        {
            CommitOrThrow();
            return true;
        }
        catch (CalcError e)
        {
            var tokens = _ed.Tokens.ToList();
            C.ShowError(e, onGoto: () =>
            {
                _ed.SetTokens(tokens);
                if (e.Position >= 0) _ed.SetCursorFromChar(e.Position);
                _fresh = false;
            }, onQuit: Load);
            return false;
        }
    }

    public override bool Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Text:
                if (_fresh) { _ed.Clear(); _fresh = false; }
                _ed.Insert(a.Text!);
                return true;
            case Cmd.Up:
                if (Commit()) { _idx = Math.Max(0, _idx - 1); Load(); }
                return true;
            case Cmd.Down:
            case Cmd.Enter:
                if (Commit()) { _idx = Math.Min(vars.Length - 1, _idx + 1); Load(); }
                return true;
            case Cmd.Clear:
                _ed.Clear();
                _fresh = false;
                return true;
            default:
                if (_ed.HandleEditKey(a))
                {
                    _fresh = false;
                    return true;
                }
                // Leaving the screen: keep a valid edit, quietly drop an invalid one.
                if (!Commit()) return true;
                return false;
        }
    }

    public override void Render(Gfx g, Rect r)
    {
        double pad = Math.Round(g.Fs * 0.6);
        double y = r.Top + pad / 2;
        g.TextLine(title, r.Left + pad, y, g.T.Accent, bold: true);
        y += g.LineH;
        double labelW = vars.Max(v => g.Width(v + "=")) + 4;
        for (int i = 0; i < vars.Length && y < r.Bottom; i++)
        {
            double x = r.Left + pad * 2;
            g.TextLine(vars[i] + "=", x, y, g.T.Dim);
            double vx = x + labelW;
            if (i == _idx)
            {
                g.Fill(new Rect(r.Left + pad * 0.6, y + 3, 3, g.LineH - 6), g.T.Accent);
                y += DrawEditor(g, _ed, vx, y, r.Right - pad - vx, true);
            }
            else
            {
                g.TextLine(C.Fmt(C.V(vars[i])), vx, y, g.T.Text);
                y += g.LineH;
            }
        }
    }
}
