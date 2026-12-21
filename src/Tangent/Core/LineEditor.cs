namespace Tangent.Core;

/// <summary>
/// One editable line. Like a handheld, it edits by token: "sin(" from the keypad is one unit
/// and DEL removes all of it. Characters typed on a PC keyboard are one token each.
/// </summary>
public sealed class LineEditor
{
    public List<string> Tokens { get; private set; } = [];
    public int Cursor { get; set; }

    public string Text => string.Concat(Tokens);
    public bool IsEmpty => Tokens.Count == 0;

    public int CursorChar
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Cursor && i < Tokens.Count; i++) n += Tokens[i].Length;
            return n;
        }
    }

    public void SetTokens(IEnumerable<string> tokens, bool cursorAtEnd = true)
    {
        Tokens = [.. tokens];
        Cursor = cursorAtEnd ? Tokens.Count : 0;
    }

    public void SetText(string text) => SetTokens(Split(text));

    /// <summary>Breaks text into tokens so known names ("sin⁻¹(", "Ans", "Xmin") delete as one unit.</summary>
    public static List<string> Split(string text)
    {
        var res = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            string? match = null;
            foreach (var t in KnownTokens)
                if (string.CompareOrdinal(text, i, t, 0, t.Length) == 0) { match = t; break; }
            match ??= text[i].ToString();
            res.Add(match);
            i += match.Length;
        }
        return res;
    }

    private static readonly string[] KnownTokens =
    [.. new[]
    {
        "sin⁻¹(", "cos⁻¹(", "tan⁻¹(", "sinh⁻¹(", "cosh⁻¹(", "tanh⁻¹(", "sinh(", "cosh(", "tanh(",
        "sin(", "cos(", "tan(", "sec(", "csc(", "cot(", "ln(", "log(", "logBASE(", "e^(", "10^(", "√(", "³√(",
        "abs(", "int(", "iPart(", "fPart(", "floor(", "ceiling(", "round(", "min(", "max(", "gcd(", "lcm(",
        "remainder(", "randInt(", "not(", "nDeriv(", "fnInt(", "fMin(", "fMax(", "Σ(", "solve(",
        "►Frac", "►Dec", "Ans", "rand", " nPr ", " nCr ", " and ", " or ", " xor ", "ˣ√", "⁻¹",
        "Xmin", "Xmax", "Xscl", "Ymin", "Ymax", "Yscl", "Xres", "TblStart", "ΔTbl",
        "Y1", "Y2", "Y3", "Y4", "Y5", "Y6", "Y7", "Y8", "Y9", "Y0",
    }.OrderByDescending(s => s.Length)];

    public void Insert(string token)
    {
        // "->" typed on a keyboard becomes the store arrow.
        if (token == ">" && Cursor > 0 && Tokens[Cursor - 1] == "-")
        {
            Tokens[Cursor - 1] = "→";
            return;
        }
        Tokens.Insert(Cursor++, token);
    }

    public void Left() { if (Cursor > 0) Cursor--; }
    public void Right() { if (Cursor < Tokens.Count) Cursor++; }
    public void ToStart() => Cursor = 0;
    public void ToEnd() => Cursor = Tokens.Count;

    /// <summary>DEL: removes the token under the cursor (or the last one at the end of the line).</summary>
    public void Delete()
    {
        if (Cursor < Tokens.Count) Tokens.RemoveAt(Cursor);
        else Backspace();
    }

    public void Backspace()
    {
        if (Cursor > 0) Tokens.RemoveAt(--Cursor);
    }

    public void Clear()
    {
        Tokens.Clear();
        Cursor = 0;
    }

    public void SetCursorFromChar(int charPos)
    {
        int n = 0;
        for (int i = 0; i < Tokens.Count; i++)
        {
            if (n + Tokens[i].Length > charPos) { Cursor = i; return; }
            n += Tokens[i].Length;
        }
        Cursor = Tokens.Count;
    }

    /// <summary>Handles the editing keys. Returns false for anything else.</summary>
    public bool HandleEditKey(KeyAction a)
    {
        switch (a.Cmd)
        {
            case Cmd.Left: Left(); return true;
            case Cmd.Right: Right(); return true;
            case Cmd.Home: ToStart(); return true;
            case Cmd.End: ToEnd(); return true;
            case Cmd.Del: Delete(); return true;
            case Cmd.Backspace: Backspace(); return true;
            case Cmd.Ins: return true;   // always in insert mode
            default: return false;
        }
    }
}
