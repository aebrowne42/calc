namespace Tangent.Engine;

/// <summary>Everything an expression can see: stored variables, angle mode and the Y= functions.</summary>
public sealed class MathEnv
{
    public Dictionary<string, double> Vars { get; }

    public bool Degrees { get; set; }

    /// <summary>Returns the parsed body of Y1..Y9,Y0 (index 0..9), or null when it is empty or invalid.</summary>
    public Func<int, Node?>? YFunction { get; set; }

    public Random Random { get; set; } = new();

    public MathEnv() : this(new Dictionary<string, double>()) { }

    public MathEnv(Dictionary<string, double> vars) => Vars = vars;

    /// <summary>Unset variables read as 0, as on a handheld.</summary>
    public double Get(string name) => Vars.TryGetValue(name, out var v) ? v : 0;

    public void Set(string name, double value) => Vars[name] = value;

    public EvalContext Strict() => new(this, lenient: false);

    public EvalContext Lenient() => new(this, lenient: true);

    /// <summary>Evaluates a bare expression (no store / conversion).</summary>
    public double Evaluate(string src)
    {
        var node = Parser.ParseExpression(src);
        return EvalContext.Check(node.Eval(Strict()), node.Pos);
    }

    /// <summary>Runs one home-screen entry: evaluates, stores (→A) and updates Ans.</summary>
    public (double Value, Statement Statement) Execute(string src)
    {
        var st = Parser.ParseStatement(src);
        double v = EvalContext.Check(st.Expr.Eval(Strict()), st.Expr.Pos);
        if (st.StoreTarget is { } target) Set(target, v);
        Set("Ans", v);
        return (v, st);
    }

    /// <summary>A fast, error-tolerant f(x) for graphing: domain errors become NaN.</summary>
    public Func<double, double> Compile(Node body, string variable = "X", bool lenient = true)
    {
        var ctx = new EvalContext(this, lenient);
        return x => ctx.WithVar(variable, x, body);
    }
}

public sealed class EvalContext
{
    public MathEnv Env { get; }
    public bool Lenient { get; }
    internal int Depth;

    public EvalContext(MathEnv env, bool lenient)
    {
        Env = env;
        Lenient = lenient;
    }

    public EvalContext AsLenient() => Lenient ? this : new EvalContext(Env, true) { Depth = Depth };

    /// <summary>Reports an error: throws in strict mode, yields NaN while graphing.</summary>
    public double Fail(ErrorKind kind, int pos) => Lenient ? double.NaN : throw new CalcError(kind, pos);

    public double WithVar(string name, double value, Node body)
    {
        var vars = Env.Vars;
        bool had = vars.TryGetValue(name, out double old);
        vars[name] = value;
        try { return body.Eval(this); }
        finally
        {
            if (had) vars[name] = old; else vars.Remove(name);
        }
    }

    public Func<double, double> Lambda(Node body, string name) => x => WithVar(name, x, body);

    internal static double Check(double v, int pos)
    {
        if (double.IsNaN(v)) throw new CalcError(ErrorKind.Domain, pos);
        if (double.IsInfinity(v)) throw new CalcError(ErrorKind.Overflow, pos);
        return v == 0 ? 0 : v;   // no "-0"
    }
}
