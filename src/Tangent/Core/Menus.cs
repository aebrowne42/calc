using Tangent.Views;

namespace Tangent.Core;

/// <summary>The handheld-style menus: MATH, TEST, VARS, ZOOM, CALC and CATALOG.</summary>
public static class Menus
{
    private static MenuItem Ins(string label, string? text = null) => new(label, c => c.InsertText(text ?? label));

    private static List<MenuItem> Inserts(params string[] items) => [.. items.Select(i => Ins(i))];

    public static MenuView Math(Calculator c) => new(c,
    [
        new("MATH",
        [
            Ins("►Frac"), Ins("►Dec"), Ins("³"), Ins("³√("), Ins("ˣ√"), Ins("fMin("), Ins("fMax("),
            Ins("nDeriv("), Ins("fnInt("), Ins("Σ("), Ins("logBASE("), Ins("solve("),
        ]),
        new("NUM", Inserts("abs(", "round(", "iPart(", "fPart(", "int(", "min(", "max(", "lcm(", "gcd(", "remainder(", "floor(", "ceiling(")),
        new("PROB", [Ins("rand"), Ins("nPr", " nPr "), Ins("nCr", " nCr "), Ins("!"), Ins("randInt(")]),
        new("TRIG", Inserts("sec(", "csc(", "cot(", "sinh(", "cosh(", "tanh(", "sinh⁻¹(", "cosh⁻¹(", "tanh⁻¹(", "°")),
    ]);

    public static MenuView Test(Calculator c) => new(c,
    [
        new("TEST", Inserts("=", "≠", ">", "≥", "<", "≤")),
        new("LOGIC", [Ins("and", " and "), Ins("or", " or "), Ins("xor", " xor "), Ins("not(")]),
    ]);

    public static MenuView Vars(Calculator c)
    {
        var stored = new List<MenuItem>();
        foreach (var name in "ABCDEFGHIJKLMNOPQRSTUVWXYZθ".Select(ch => ch.ToString()))
            if (c.Env.Vars.TryGetValue(name, out double v))
                stored.Add(new MenuItem($"{name} = {c.FmtFit(v, 14)}", cc => cc.InsertText(name)));
        if (stored.Count == 0) stored.Add(new MenuItem("(nothing stored yet: try 5→A)", _ => { }));

        return new MenuView(c,
        [
            new("Y-VARS", [.. Enumerable.Range(0, 10).Select(i => Ins(YEditorView.Name(i)))]),
            new("WINDOW", Inserts("Xmin", "Xmax", "Xscl", "Ymin", "Ymax", "Yscl", "Xres", "TblStart", "ΔTbl")),
            new("STORED", stored),
        ]);
    }

    public static MenuView Zoom(Calculator c)
    {
        MenuItem Z(string label, Action<GraphView> run) => new(label, cc =>
        {
            cc.Show(cc.Graph);
            run(cc.Graph);
            cc.Touch();
        });

        return new MenuView(c,
        [
            new("ZOOM",
            [
                Z("ZBox", g => g.BeginBox()),
                Z("Zoom In", g => g.BeginZoomPick(2)),
                Z("Zoom Out", g => g.BeginZoomPick(0.5)),
                Z("ZDecimal", g => g.Zoom("ZDecimal")),
                Z("ZSquare", g => g.Zoom("ZSquare")),
                Z("ZStandard", g => g.Zoom("ZStandard")),
                Z("ZTrig", g => g.Zoom("ZTrig")),
                Z("ZInteger", g => g.Zoom("ZInteger")),
                Z("ZoomFit", g => g.Zoom("ZoomFit")),
            ]),
            new("MEMORY",
            [
                Z("ZPrevious", g => g.Zoom("ZPrevious")),
                Z("ZoomSto", g => g.Zoom("ZoomSto")),
                Z("ZoomRcl", g => g.Zoom("ZoomRcl")),
            ]),
        ]);
    }

    public static MenuView Calc(Calculator c)
    {
        MenuItem K(string label, CalcKind kind) => new(label, cc =>
        {
            cc.Show(cc.Graph);
            cc.Graph.BeginCalc(kind);
        });

        return new MenuView(c,
        [
            new("CALCULATE",
            [
                K("value", CalcKind.Value),
                K("zero", CalcKind.Zero),
                K("minimum", CalcKind.Minimum),
                K("maximum", CalcKind.Maximum),
                K("intersect", CalcKind.Intersect),
                K("dy/dx", CalcKind.Derivative),
                K("∫f(x)dx", CalcKind.Integral),
                K("tangent", CalcKind.Tangent),
                K("inflection", CalcKind.Inflection),
            ]),
        ]);
    }

    public static MenuView Catalog(Calculator c)
    {
        string[] all =
        [
            "abs(", "and", "Ans", "ceiling(", "cos(", "cos⁻¹(", "cosh(", "cosh⁻¹(", "cot(", "csc(", "e", "e^(",
            "floor(", "fMax(", "fMin(", "fnInt(", "fPart(", "gcd(", "int(", "iPart(", "lcm(", "ln(", "log(",
            "logBASE(", "max(", "min(", "nCr", "nDeriv(", "not(", "nPr", "or", "π", "rand", "randInt(",
            "remainder(", "round(", "sec(", "sin(", "sin⁻¹(", "sinh(", "sinh⁻¹(", "solve(", "tan(", "tan⁻¹(",
            "tanh(", "tanh⁻¹(", "xor", "Σ(", "√(", "³√(", "ˣ√", "►Dec", "►Frac", "→",
        ];
        var items = all
            .OrderBy(s => s.TrimStart(), StringComparer.OrdinalIgnoreCase)
            .Select(s => s is "and" or "or" or "xor" or "nCr" or "nPr" ? Ins(s, " " + s + " ") : Ins(s))
            .ToList();
        return new MenuView(c, [new("CATALOG", items)], catalog: true);
    }
}
