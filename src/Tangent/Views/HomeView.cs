using System.Windows;
using System.Windows.Media;
using Tangent.Core;
using Tangent.Engine;

namespace Tangent.Views;

/// <summary>The home screen: entries on the left, answers on the right, history you can scroll up into and reuse.</summary>
public sealed class HomeView(Calculator c) : View(c)
{
    public LineEditor Ed { get; } = new();

    private int _sel = -1;          // selected history line: 2k = entry k, 2k+1 = answer k
    private int _recall = -1;       // position in ENTRY recall

    public override string Title => "";
    public override bool AcceptsText => true;

    private static readonly HashSet<string> AnsOps = ["+", "*", "/", "^", "²", "³", "⁻¹", "!", "→", "►Frac", "►Dec", " nPr ", " nCr "];

    private int SelectableCount => C.S.History.Count * 2;

    public override bool Handle(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Text:
                _sel = -1;
                if (Ed.IsEmpty && (AnsOps.Contains(a.Text!) || (a.AutoAns && a.Text == "-")))
                    Ed.Insert("Ans");
                Ed.Insert(a.Text!);
                return true;

            case Cmd.Enter:
                if (_sel >= 0) PasteSelection();
                else Execute();
                return true;

            case Cmd.Clear:
                if (_sel >= 0) _sel = -1;
                else if (!Ed.IsEmpty) Ed.Clear();
                else C.S.History.Clear();
                _recall = -1;
                return true;

            case Cmd.Up:
                if (SelectableCount == 0) return true;
                _sel = _sel < 0 ? SelectableCount - 1 : Math.Max(0, _sel - 1);
                return true;

            case Cmd.Down:
                if (_sel >= 0 && ++_sel >= SelectableCount) _sel = -1;
                return true;

            case Cmd.Entry:
                RecallEntry();
                return true;

            default:
                if (Ed.HandleEditKey(a))
                {
                    _sel = -1;
                    return true;
                }
                return false;
        }
    }

    /// <summary>2nd ENTER: steps back through earlier entries.</summary>
    public void RecallEntry()
    {
        var entries = C.S.Entries;
        if (entries.Count == 0) return;
        _recall = (_recall + 1) % entries.Count;
        Ed.SetTokens(entries[entries.Count - 1 - _recall]);
        _sel = -1;
    }

    private void PasteSelection()
    {
        var item = C.S.History[_sel / 2];
        var tokens = _sel % 2 == 0 ? item.Entry : LineEditor.Split(item.Result);
        foreach (var t in tokens) Ed.Insert(t);
        _sel = -1;
    }

    private void Execute()
    {
        var tokens = Ed.IsEmpty
            ? (C.S.Entries.Count > 0 ? C.S.Entries[^1] : null)   // ENTER on an empty line repeats the last entry
            : [.. Ed.Tokens];
        if (tokens is null || tokens.Count == 0) return;
        string text = string.Concat(tokens);
        _recall = -1;

        if (C.S.Entries.Count == 0 || !C.S.Entries[^1].SequenceEqual(tokens))
            C.S.Entries.Add(tokens);

        try
        {
            var (v, st) = C.Env.Execute(text);
            string result = st.Convert == "Frac" ? NumberFormat.Fraction(v) ?? C.Fmt(v) : C.Fmt(v);
            C.S.History.Add(new HistoryItem { Entry = tokens, Result = result });
            if (C.S.History.Count > 100) C.S.History.RemoveAt(0);
            Ed.Clear();
            C.Touch();
        }
        catch (CalcError e)
        {
            C.ShowError(e,
                onGoto: () =>
                {
                    Ed.SetTokens(tokens);
                    if (e.Position >= 0) Ed.SetCursorFromChar(e.Position);
                },
                onQuit: () => Ed.Clear());
        }
    }

    private readonly record struct Row(string Text, bool Right, int Sel, bool Editor, int Start, int Len);

    public override void Render(Gfx g, Rect r)
    {
        double pad = Math.Round(g.Fs * 0.6);
        double width = r.Width - 2 * pad;
        var rows = new List<Row>();
        var hist = C.S.History;
        for (int k = 0; k < hist.Count; k++)
        {
            string entry = string.Concat(hist[k].Entry);
            foreach (var (s, l) in g.Wrap(entry, width)) rows.Add(new Row(entry.Substring(s, l), false, 2 * k, false, 0, 0));
            rows.Add(new Row(hist[k].Result, true, 2 * k + 1, false, 0, 0));
        }
        string edText = Ed.Text;
        int edFirst = rows.Count;
        foreach (var (s, l) in g.Wrap(edText, width)) rows.Add(new Row("", false, -1, true, s, l));

        int fit = Math.Max(1, (int)((r.Height - pad) / g.LineH));
        int first = Math.Max(0, rows.Count - fit);
        if (_sel >= 0)
        {
            int selRow = rows.FindIndex(x => x.Sel == _sel);
            if (selRow < first) first = selRow;
        }

        double y = r.Top + pad / 2;
        int ci = Ed.CursorChar;
        for (int i = first; i < rows.Count && i < first + fit; i++, y += g.LineH)
        {
            var row = rows[i];
            if (row.Editor)
            {
                if (row.Len > 0) g.TextLine(edText.Substring(row.Start, row.Len), r.Left + pad, y, g.T.Text);
                bool last = i == rows.Count - 1;
                if (_sel < 0 && C.CursorOn && ci >= row.Start && (ci < row.Start + row.Len || last))
                    g.Caret(r.Left + pad + g.StrW(edText, row.Start, ci - row.Start), y, C.CursorKind);
                continue;
            }
            bool selected = row.Sel == _sel;
            double w = g.Width(row.Text);
            double x = row.Right ? r.Right - pad - w : r.Left + pad;
            if (selected)
                g.RoundRect(new Rect(x - 4, y + 1, w + 8, g.LineH - 2), g.T.SelBg, null, 4);
            g.TextLine(row.Text, x, y, selected ? g.T.SelText : row.Right ? g.T.Text : g.T.Dim);
        }

        if (hist.Count == 0 && Ed.IsEmpty)
        {
            const string hint = "Type an expression, or press Y= to graph";
            g.Text(hint, r.Left + pad, r.Bottom - pad - g.Fs, g.T.Dim, g.Fs * 0.72, mono: false);
        }
        _ = edFirst;
    }
}
