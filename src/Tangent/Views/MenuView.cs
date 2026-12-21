using System.Windows;
using Tangent.Core;

namespace Tangent.Views;

public sealed record MenuItem(string Label, Action<Calculator> Run);

public sealed record MenuTab(string Name, List<MenuItem> Items);

/// <summary>A full-screen tabbed menu. Number/letter keys pick items directly, as on a handheld.</summary>
public sealed class MenuView(Calculator c, List<MenuTab> tabs, bool catalog = false)
{
    private const string Keys = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private int _tab, _idx, _scroll;

    private List<MenuItem> Items => tabs[_tab].Items;

    public bool Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Left when tabs.Count > 1: _tab = (_tab + tabs.Count - 1) % tabs.Count; _idx = _scroll = 0; return true;
            case Cmd.Right when tabs.Count > 1: _tab = (_tab + 1) % tabs.Count; _idx = _scroll = 0; return true;
            case Cmd.Left or Cmd.Right: return true;
            case Cmd.Up: _idx = (_idx + Items.Count - 1) % Items.Count; return true;
            case Cmd.Down: _idx = (_idx + 1) % Items.Count; return true;
            case Cmd.Enter: Select(_idx); return true;
            case Cmd.Clear or Cmd.Quit: c.Menu = null; return true;
            case Cmd.Text:
            {
                string t = a.Text!.Trim().ToUpperInvariant();
                if (t.Length != 1) return true;
                if (catalog)
                {
                    int i = Items.FindIndex(m => m.Label.TrimStart().StartsWith(t, StringComparison.OrdinalIgnoreCase));
                    if (i >= 0) _idx = i;
                    return true;
                }
                int k = Keys.IndexOf(t[0]);
                if (k >= 0 && k < Items.Count) Select(k);
                return true;
            }
            default:
                return false;   // e.g. GRAPH while a menu is open: close it and go
        }
    }

    private void Select(int i)
    {
        c.Menu = null;
        Items[i].Run(c);
    }

    public void Render(Gfx g, Rect r)
    {
        g.Fill(r, g.T.ScreenBg);
        double pad = Math.Round(g.Fs * 0.6);
        double y = r.Top + pad / 2;

        double x = r.Left + pad;
        for (int t = 0; t < tabs.Count; t++)
        {
            double w = g.Width(tabs[t].Name, bold: true);
            if (t == _tab) g.RoundRect(new Rect(x - 6, y + 2, w + 12, g.LineH - 4), g.T.SelBg, null, 4);
            g.TextLine(tabs[t].Name, x, y, t == _tab ? g.T.SelText : g.T.Dim, bold: true);
            x += w + 22;
        }
        y += g.LineH * 1.1;

        int fit = Math.Max(1, (int)((r.Bottom - y) / g.LineH));
        if (_idx < _scroll) _scroll = _idx;
        if (_idx >= _scroll + fit) _scroll = _idx - fit + 1;

        for (int i = _scroll; i < Items.Count && i < _scroll + fit; i++, y += g.LineH)
        {
            bool sel = i == _idx;
            double lx = r.Left + pad;
            string key = catalog ? "" : (i < Keys.Length ? Keys[i] + ":" : "  ");
            if (sel)
                g.RoundRect(new Rect(lx - 4, y + 1, r.Width - 2 * pad + 8, g.LineH - 2), g.T.SelBg, null, 4);
            double kw = key.Length > 0 ? g.TextLine(key, lx, y, sel ? g.T.SelText : g.T.Accent, bold: true) : 0;
            g.TextLine(Items[i].Label, lx + kw + 2, y, sel ? g.T.SelText : g.T.Text);
        }
        if (_scroll + fit < Items.Count)
            g.TextLine("↓", r.Right - pad - g.CharW('↓'), r.Bottom - g.LineH, g.T.Dim);
        if (_scroll > 0)
            g.TextLine("↑", r.Right - pad - g.CharW('↑'), r.Top + pad / 2 + g.LineH * 1.1, g.T.Dim);
    }
}

/// <summary>"ERR:SYNTAX  1:Quit  2:Goto".</summary>
public sealed class ErrorOverlay(Calculator c, string title, Action? onGoto, Action? onQuit)
{
    private int _sel;
    private int Count => onGoto is null ? 1 : 2;

    public void Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Up: _sel = (_sel + Count - 1) % Count; break;
            case Cmd.Down: _sel = (_sel + 1) % Count; break;
            case Cmd.Enter: Choose(_sel); break;
            case Cmd.Text when a.Text == "1": Choose(0); break;
            case Cmd.Text when a.Text == "2" && Count > 1: Choose(1); break;
            case Cmd.Clear or Cmd.Quit: Choose(0); break;
        }
    }

    private void Choose(int i)
    {
        c.Error = null;
        if (i == 1) onGoto?.Invoke();
        else onQuit?.Invoke();
    }

    public void Render(Gfx g, Rect r)
    {
        g.Fill(r, g.T.ScreenBg);
        double pad = Math.Round(g.Fs * 0.6);
        double y = r.Top + pad / 2;
        g.TextLine(title, r.Left + pad, y, g.T.Error, bold: true);
        y += g.LineH * 1.3;
        string[] opts = Count == 1 ? ["Quit"] : ["Quit", "Goto"];
        for (int i = 0; i < opts.Length; i++, y += g.LineH)
        {
            bool sel = i == _sel;
            double x = r.Left + pad;
            string key = $"{i + 1}:";
            if (sel) g.RoundRect(new Rect(x - 4, y + 1, g.Width(key + opts[i]) + 8, g.LineH - 2), g.T.SelBg, null, 4);
            double kw = g.TextLine(key, x, y, sel ? g.T.SelText : g.T.Accent, bold: true);
            g.TextLine(opts[i], x + kw, y, sel ? g.T.SelText : g.T.Text);
        }
    }
}
