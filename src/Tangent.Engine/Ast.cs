namespace Tangent.Engine;

public abstract class Node
{
    public int Pos { get; init; }
    public abstract double Eval(EvalContext c);
}

public sealed class Statement
{
    public required Node Expr { get; init; }
    public string? StoreTarget { get; init; }
    /// <summary>"Frac", "Dec" or null.</summary>
    public string? Convert { get; init; }
}

public sealed class NumNode(double value) : Node
{
    public double Value { get; } = value;
    public override double Eval(EvalContext c) => Value;
}

public sealed class VarNode(string name) : Node
{
    public string Name { get; } = name;
    public override double Eval(EvalContext c) => c.Env.Get(Name);
}

public sealed class ConstNode(string name) : Node
{
    public string Name { get; } = name;
    public override double Eval(EvalContext c) => Name switch
    {
        "π" => Math.PI,
        "e" => Math.E,
        "rand" => c.Env.Random.NextDouble(),
        _ => c.Fail(ErrorKind.Syntax, Pos),
    };
}

public sealed class NegNode(Node operand) : Node
{
    public Node Operand { get; } = operand;
    public override double Eval(EvalContext c) => -Operand.Eval(c);
}

public sealed class YRefNode(int index, Node? arg) : Node
{
    public int Index { get; } = index;
    public Node? Arg { get; } = arg;

    public override double Eval(EvalContext c)
    {
        var body = c.Env.YFunction?.Invoke(Index);
        if (body is null) return c.Fail(ErrorKind.Invalid, Pos);
        if (c.Depth > 24) return c.Fail(ErrorKind.Recursion, Pos);
        c.Depth++;
        try
        {
            if (Arg is null) return body.Eval(c);
            double x = Arg.Eval(c);
            return c.WithVar("X", x, body);
        }
        finally { c.Depth--; }
    }
}

public sealed class PostfixNode(string op, Node operand) : Node
{
    public string Op { get; } = op;
    public Node Operand { get; } = operand;

    public override double Eval(EvalContext c)
    {
        double x = Operand.Eval(c);
        if (double.IsNaN(x)) return x;
        switch (Op)
        {
            case "²": return Ops.Overflow(c, x * x, Pos);
            case "³": return Ops.Overflow(c, x * x * x, Pos);
            case "⁻¹": return x == 0 ? c.Fail(ErrorKind.DivideByZero, Pos) : 1 / x;
            case "°": return c.Env.Degrees ? x : x * Math.PI / 180;
            case "!": return Ops.Factorial(c, x, Pos);
            default: return c.Fail(ErrorKind.Syntax, Pos);
        }
    }
}

public sealed class BinaryNode(string op, Node left, Node right) : Node
{
    public string Op { get; } = op;
    public Node Left { get; } = left;
    public Node Right { get; } = right;

    public override double Eval(EvalContext c)
    {
        double a = Left.Eval(c);
        double b = Right.Eval(c);
        if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
        switch (Op)
        {
            case "+": return Ops.Overflow(c, a + b, Pos);
            case "-": return Ops.Overflow(c, a - b, Pos);
            case "*": return Ops.Overflow(c, a * b, Pos);
            case "/": return b == 0 ? c.Fail(ErrorKind.DivideByZero, Pos) : Ops.Overflow(c, a / b, Pos);
            case "^": return Ops.Pow(c, a, b, Pos);
            case "xroot": return Ops.Root(c, b, a, Pos);
            case "nPr": return Ops.Perm(c, a, b, Pos, choose: false);
            case "nCr": return Ops.Perm(c, a, b, Pos, choose: true);
            case "=": return Ops.Close(a, b) ? 1 : 0;
            case "≠": return Ops.Close(a, b) ? 0 : 1;
            case "<": return a < b && !Ops.Close(a, b) ? 1 : 0;
            case ">": return a > b && !Ops.Close(a, b) ? 1 : 0;
            case "≤": return a <= b || Ops.Close(a, b) ? 1 : 0;
            case "≥": return a >= b || Ops.Close(a, b) ? 1 : 0;
            case "and": return a != 0 && b != 0 ? 1 : 0;
            case "or": return a != 0 || b != 0 ? 1 : 0;
            case "xor": return (a != 0) ^ (b != 0) ? 1 : 0;
            default: return c.Fail(ErrorKind.Syntax, Pos);
        }
    }
}

public sealed class CallNode(string name, Node[] args) : Node
{
    public string Name { get; } = name;
    public Node[] Args { get; } = args;

    public override double Eval(EvalContext c)
    {
        Span<double> a = stackalloc double[Args.Length];
        for (int i = 0; i < Args.Length; i++)
        {
            a[i] = Args[i].Eval(c);
            if (double.IsNaN(a[i])) return double.NaN;
        }
        return Ops.Call(c, Name, a, Pos);
    }
}

/// <summary>Functions that evaluate an expression against a dummy variable: nDeriv(, fnInt(, fMin(, fMax(, Σ(, solve(.</summary>
public sealed class BoundCallNode(string name, Node body, string variable, Node[] args) : Node
{
    public string Name { get; } = name;
    public Node Body { get; } = body;
    public string Variable { get; } = variable;
    public Node[] Args { get; } = args;

    public override double Eval(EvalContext c)
    {
        var a = new double[Args.Length];
        for (int i = 0; i < Args.Length; i++)
        {
            a[i] = Args[i].Eval(c);
            if (double.IsNaN(a[i])) return double.NaN;
        }
        if (c.Depth > 6) return c.Fail(ErrorKind.Recursion, Pos);
        c.Depth++;
        try { return Run(c, a); }
        finally { c.Depth--; }
    }

    private double Run(EvalContext c, double[] a)
    {
        var f = c.Lambda(Body, Variable);
        switch (Name)
        {
            case "nDeriv":   // nDeriv(expr, var, value [, h])
            {
                double d = a.Length > 1
                    ? (a[1] == 0 ? c.Fail(ErrorKind.Domain, Pos) : (f(a[0] + a[1]) - f(a[0] - a[1])) / (2 * a[1]))
                    : Numerics.Derivative(f, a[0]);
                return double.IsNaN(d) ? c.Fail(ErrorKind.Domain, Pos) : d;
            }
            case "fnInt":    // fnInt(expr, var, lower, upper [, tol])
            {
                var (v, ok) = Numerics.Integrate(f, a[0], a[1], a.Length > 2 ? Math.Abs(a[2]) : 1e-10);
                if (double.IsNaN(v)) return c.Fail(ErrorKind.Domain, Pos);
                return ok ? v : c.Fail(ErrorKind.TolNotMet, Pos);
            }
            case "fMin":     // fMin(expr, var, lower, upper) -> x
            case "fMax":
            {
                var g = c.AsLenient().Lambda(Body, Variable);
                double lo = Math.Min(a[0], a[1]), hi = Math.Max(a[0], a[1]);
                if (lo == hi) return c.Fail(ErrorKind.Domain, Pos);
                double x = Numerics.GlobalExtremum(g, lo, hi, Name == "fMax");
                return double.IsNaN(x) ? c.Fail(ErrorKind.Domain, Pos) : x;
            }
            case "sum":      // Σ(expr, var, start, end [, step])
            {
                double step = a.Length > 2 ? a[2] : 1;
                if (step == 0 || (a[1] - a[0]) / step > 1_000_000) return c.Fail(ErrorKind.Argument, Pos);
                double s = 0;
                if (step > 0) for (double k = a[0]; k <= a[1] + 1e-9 * step; k += step) s += f(k);
                else for (double k = a[0]; k >= a[1] + 1e-9 * step; k += step) s += f(k);
                return Ops.Overflow(c, s, Pos);
            }
            case "solve":    // solve(expr, var, guess [, lower, upper])
            {
                var g = c.AsLenient().Lambda(Body, Variable);
                double lo = a.Length > 2 ? Math.Min(a[1], a[2]) : double.NegativeInfinity;
                double hi = a.Length > 2 ? Math.Max(a[1], a[2]) : double.PositiveInfinity;
                double r = Numerics.Solve(g, a[0], lo, hi);
                return double.IsNaN(r) ? c.Fail(ErrorKind.NoSignChange, Pos) : r;
            }
            default:
                return c.Fail(ErrorKind.Syntax, Pos);
        }
    }
}
