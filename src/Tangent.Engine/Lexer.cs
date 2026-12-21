using System.Globalization;
using System.Text;

namespace Tangent.Engine;

public enum TokKind { Number, Var, Const, Func, YRef, Op, Postfix, LParen, RParen, Comma, Store, Convert, End }

/// <param name="Text">Canonical spelling (e.g. "asin" for "sin⁻¹(").</param>
/// <param name="Index">For YRef: 0..9 meaning Y1..Y9,Y0.</param>
public readonly record struct Token(TokKind Kind, string Text, int Pos, double Number = 0, int Index = 0);

/// <summary>
/// Turns calculator text into tokens. Accepts both the handheld spellings
/// ("sin⁻¹(", "√(", "→", "ᴇ") and plain-keyboard spellings ("asin(", "sqrt(", "->", "pi").
/// </summary>
public static class Lexer
{
    private sealed record Word(string Text, TokKind Kind, string Canon, bool NeedsParen);

    public static readonly string[] WindowVars =
        ["Xmin", "Xmax", "Xscl", "Ymin", "Ymax", "Yscl", "Xres", "TblStart", "ΔTbl"];

    private static readonly Word[] Words = BuildWords();

    private static Word[] BuildWords()
    {
        var w = new List<Word>();
        void F(string canon, params string[] spellings)
        {
            foreach (var s in spellings) w.Add(new Word(s, TokKind.Func, canon, true));
        }
        void K(TokKind kind, string canon, params string[] spellings)
        {
            foreach (var s in spellings) w.Add(new Word(s, kind, canon, false));
        }

        F("sin", "sin"); F("cos", "cos"); F("tan", "tan");
        F("asin", "sin⁻¹", "asin", "arcsin"); F("acos", "cos⁻¹", "acos", "arccos"); F("atan", "tan⁻¹", "atan", "arctan");
        F("sinh", "sinh"); F("cosh", "cosh"); F("tanh", "tanh");
        F("asinh", "sinh⁻¹", "asinh"); F("acosh", "cosh⁻¹", "acosh"); F("atanh", "tanh⁻¹", "atanh");
        F("sec", "sec"); F("csc", "csc"); F("cot", "cot");
        F("ln", "ln"); F("log", "log"); F("logBASE", "logBASE"); F("exp", "exp");
        F("sqrt", "√", "sqrt"); F("cbrt", "³√", "cbrt");
        F("abs", "abs"); F("int", "int"); F("iPart", "iPart"); F("fPart", "fPart");
        F("floor", "floor"); F("ceiling", "ceiling", "ceil");
        F("round", "round"); F("min", "min"); F("max", "max"); F("gcd", "gcd"); F("lcm", "lcm");
        F("remainder", "remainder", "mod");
        F("randInt", "randInt"); F("not", "not");
        F("nDeriv", "nDeriv"); F("fnInt", "fnInt"); F("fMin", "fMin"); F("fMax", "fMax");
        F("sum", "Σ", "sum"); F("solve", "solve");

        K(TokKind.Const, "π", "π", "pi");
        K(TokKind.Const, "e", "e");
        K(TokKind.Const, "rand", "rand");
        K(TokKind.Var, "Ans", "Ans");
        foreach (var v in WindowVars) K(TokKind.Var, v, v);
        K(TokKind.Var, "ΔTbl", "DeltaTbl");

        K(TokKind.Op, "and", "and"); K(TokKind.Op, "or", "or"); K(TokKind.Op, "xor", "xor");
        K(TokKind.Op, "nPr", "nPr"); K(TokKind.Op, "nCr", "nCr"); K(TokKind.Op, "xroot", "ˣ√");
        K(TokKind.Op, "≤", "≤", "<="); K(TokKind.Op, "≥", "≥", ">="); K(TokKind.Op, "≠", "≠", "!=", "<>");
        K(TokKind.Op, "=", "="); K(TokKind.Op, "<", "<"); K(TokKind.Op, ">", ">");
        K(TokKind.Op, "+", "+"); K(TokKind.Op, "-", "-", "−"); K(TokKind.Op, "*", "*", "×", "·");
        K(TokKind.Op, "/", "/", "÷"); K(TokKind.Op, "^", "^");

        K(TokKind.Postfix, "⁻¹", "⁻¹"); K(TokKind.Postfix, "²", "²"); K(TokKind.Postfix, "³", "³");
        K(TokKind.Postfix, "!", "!"); K(TokKind.Postfix, "°", "°");

        K(TokKind.Store, "→", "→", "->");
        K(TokKind.Convert, "Frac", "►Frac", ">Frac"); K(TokKind.Convert, "Dec", "►Dec", ">Dec");

        // Longest spelling wins, so "sinh⁻¹(" beats "sinh(" beats "sin(" and "exp(" beats "e".
        return [.. w.OrderByDescending(x => x.Text.Length)];
    }

    public static bool IsFunctionName(string canon) => Words.Any(w => w.Kind == TokKind.Func && w.Canon == canon);

    public static List<Token> Tokenize(string src)
    {
        var toks = new List<Token>();
        int i = 0;
        while (i < src.Length)
        {
            char c = src[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            if (char.IsAsciiDigit(c) || c == '.' || c == 'ᴇ')
            {
                toks.Add(LexNumber(src, ref i));
                continue;
            }

            // Y1..Y9, Y0 function references.
            if ((c == 'Y' || c == 'y') && i + 1 < src.Length && char.IsAsciiDigit(src[i + 1]))
            {
                int d = src[i + 1] - '0';
                toks.Add(new Token(TokKind.YRef, "Y" + d, i, Index: d == 0 ? 9 : d - 1));
                i += 2;
                continue;
            }

            if (TryWord(src, ref i, toks)) continue;

            switch (c)
            {
                case '(': toks.Add(new Token(TokKind.LParen, "(", i)); i++; continue;
                case ')': toks.Add(new Token(TokKind.RParen, ")", i)); i++; continue;
                case ',': toks.Add(new Token(TokKind.Comma, ",", i)); i++; continue;
                case 'θ': toks.Add(new Token(TokKind.Var, "θ", i)); i++; continue;
            }

            if (char.IsAsciiLetter(c))
            {
                toks.Add(new Token(TokKind.Var, char.ToUpperInvariant(c).ToString(), i));
                i++;
                continue;
            }

            throw new CalcError(ErrorKind.Syntax, i);
        }
        toks.Add(new Token(TokKind.End, "", src.Length));
        return toks;
    }

    private static bool TryWord(string src, ref int i, List<Token> toks)
    {
        foreach (var w in Words)
        {
            if (i + w.Text.Length > src.Length) continue;
            bool exact = string.CompareOrdinal(src, i, w.Text, 0, w.Text.Length) == 0;
            bool loose = !exact && w.Kind == TokKind.Func && w.Text.Length > 1 && w.Text.All(char.IsAsciiLetter)
                         && string.Compare(src, i, w.Text, 0, w.Text.Length, StringComparison.OrdinalIgnoreCase) == 0;
            if (!exact && !loose) continue;

            int end = i + w.Text.Length;
            if (w.NeedsParen)
            {
                int j = end;
                while (j < src.Length && src[j] == ' ') j++;
                if (j >= src.Length || src[j] != '(')
                {
                    if (loose) continue;          // "ABS" without "(" is just A*B*S
                    throw new CalcError(ErrorKind.Syntax, end);
                }
                end = j + 1;                      // the "(" belongs to the function token
            }
            toks.Add(new Token(w.Kind, w.Canon, i));
            i = end;
            return true;
        }
        return false;
    }

    private static Token LexNumber(string src, ref int i)
    {
        int start = i;
        var sb = new StringBuilder();
        bool sawDigit = false, sawDot = false;
        while (i < src.Length && (char.IsAsciiDigit(src[i]) || (src[i] == '.' && !sawDot)))
        {
            if (src[i] == '.') sawDot = true; else sawDigit = true;
            sb.Append(src[i++]);
        }
        if (sawDot && !sawDigit && (i >= src.Length || src[i] != 'ᴇ'))
            throw new CalcError(ErrorKind.Syntax, start);
        if (!sawDigit) sb.Clear().Append('1');   // "ᴇ3" means 1ᴇ3

        if (i < src.Length && src[i] == 'ᴇ')
        {
            i++;
            sb.Append('E');
            if (i < src.Length && (src[i] == '-' || src[i] == '−' || src[i] == '+'))
            {
                sb.Append(src[i] == '+' ? '+' : '-');
                i++;
            }
            int expStart = i;
            while (i < src.Length && char.IsAsciiDigit(src[i])) sb.Append(src[i++]);
            if (i == expStart) throw new CalcError(ErrorKind.Syntax, i);
        }

        if (!double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            throw new CalcError(ErrorKind.Syntax, start);
        if (double.IsInfinity(v)) throw new CalcError(ErrorKind.Overflow, start);
        return new Token(TokKind.Number, src[start..i], start, v);
    }
}
