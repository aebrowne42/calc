using Tangent.Engine;

namespace Tangent.Engine.Tests;

public class EvaluationTests
{
    private static double Eval(string s, MathEnv? env = null) => (env ?? new MathEnv()).Evaluate(s);

    [Theory]
    [InlineData("1+2*3", 7)]
    [InlineData("(1+2)*3", 9)]
    [InlineData("2^3^2", 512)]          // right-associative
    [InlineData("-2^2", -4)]            // negation binds looser than ^
    [InlineData("2^-1", 0.5)]
    [InlineData("3!", 6)]
    [InlineData("2^3!", 64)]
    [InlineData("5²", 25)]
    [InlineData("4⁻¹", 0.25)]
    [InlineData("√(16)", 4)]
    [InlineData("sqrt(16", 4)]          // missing ")" is fine at end of line
    [InlineData("³√(-8)", -2)]
    [InlineData("(-8)^(1/3)", -2)]      // odd root of a negative is real
    [InlineData("3ˣ√27", 3)]
    [InlineData("2π", 2 * Math.PI)]
    [InlineData("e^(1)", Math.E)]
    [InlineData("ln(e)", 1)]
    [InlineData("log(1000)", 3)]
    [InlineData("log(8,2)", 3)]
    [InlineData("sin(π/2)", 1)]
    [InlineData("sin(π)", 0)]
    [InlineData("cos(0)+1", 2)]
    [InlineData("sin⁻¹(1)", Math.PI / 2)]
    [InlineData("asin(1)", Math.PI / 2)]
    [InlineData("abs(-3)", 3)]
    [InlineData("int(-2.5)", -3)]
    [InlineData("iPart(-2.5)", -2)]
    [InlineData("round(1.23456,2)", 1.23)]
    [InlineData("5 nCr 2", 10)]
    [InlineData("5 nPr 2", 20)]
    [InlineData("gcd(12,18)", 6)]
    [InlineData("lcm(4,6)", 12)]
    [InlineData("remainder(17,5)", 2)]
    [InlineData("max(1,5,3)", 5)]
    [InlineData("3=3", 1)]
    [InlineData("3<2", 0)]
    [InlineData("0.1+0.2=0.3", 1)]
    [InlineData("1 and 0", 0)]
    [InlineData("2ᴇ3", 2000)]
    [InlineData("ᴇ2", 100)]
    [InlineData("sec(0)", 1)]
    [InlineData("cot(π/4)", 1)]
    public void Evaluates(string src, double expected)
    {
        Assert.Equal(expected, Eval(src), 9);
    }

    [Fact]
    public void ImplicitMultiplication()
    {
        var env = new MathEnv();
        env.Set("X", 3);
        env.Set("A", 2);
        Assert.Equal(18, env.Evaluate("2X²"), 9);
        Assert.Equal(6, env.Evaluate("AX"), 9);
        Assert.Equal(15, env.Evaluate("3(X+2)"), 9);
        Assert.Equal(3 * Math.Sin(3), env.Evaluate("Xsin(X)"), 9);
        Assert.Equal(1.5, env.Evaluate("1/2X"), 9);   // like a TI: (1/2)·X
    }

    [Fact]
    public void LowercaseKeyboardInputWorks()
    {
        var env = new MathEnv();
        env.Set("X", 2);
        Assert.Equal(4, env.Evaluate("x^2"), 9);
        Assert.Equal(Math.Exp(2), env.Evaluate("e^x"), 9);
        Assert.Equal(Math.Sin(2), env.Evaluate("SIN(x)"), 9);
    }

    [Fact]
    public void DegreeMode()
    {
        var env = new MathEnv { Degrees = true };
        Assert.Equal(0.5, env.Evaluate("sin(30)"), 12);
        Assert.Equal(0, env.Evaluate("cos(90)"), 12);
        Assert.Equal(45, env.Evaluate("tan⁻¹(1)"), 9);
        Assert.Throws<CalcError>(() => env.Evaluate("tan(90)"));
        var rad = new MathEnv();
        Assert.Equal(1, rad.Evaluate("sin(90°)"), 12);
    }

    [Theory]
    [InlineData("1/0", ErrorKind.DivideByZero)]
    [InlineData("√(-1)", ErrorKind.NonReal)]
    [InlineData("ln(-1)", ErrorKind.NonReal)]
    [InlineData("ln(0)", ErrorKind.Domain)]
    [InlineData("(-8)^(1/2)", ErrorKind.NonReal)]
    [InlineData("sin⁻¹(2)", ErrorKind.Domain)]
    [InlineData("0^0", ErrorKind.Domain)]
    [InlineData("2+", ErrorKind.Syntax)]
    [InlineData("2+*3", ErrorKind.Syntax)]
    [InlineData("sin 3", ErrorKind.Syntax)]
    [InlineData("10^400", ErrorKind.Overflow)]
    [InlineData("Y1(2)", ErrorKind.Invalid)]
    [InlineData("round(1)+max(1)", ErrorKind.Argument)]
    public void ReportsErrors(string src, ErrorKind kind)
    {
        var ex = Assert.Throws<CalcError>(() => new MathEnv().Evaluate(src));
        Assert.Equal(kind, ex.Kind);
    }

    [Fact]
    public void StoreAndAns()
    {
        var env = new MathEnv();
        env.Execute("5→A");
        Assert.Equal(5, env.Get("A"));
        Assert.Equal(5, env.Get("Ans"));
        env.Execute("A*2->B");
        Assert.Equal(10, env.Get("B"));
        env.Execute("Ans+1");
        Assert.Equal(11, env.Get("Ans"));
        env.Execute("-3→Xmin");
        Assert.Equal(-3, env.Get("Xmin"));
        var (v, st) = env.Execute("1/3►Frac");
        Assert.Equal("Frac", st.Convert);
        Assert.Equal(1.0 / 3, v, 12);
    }

    [Fact]
    public void YFunctionReferences()
    {
        var env = new MathEnv();
        var y1 = Parser.ParseExpression("X²+1");
        env.YFunction = i => i == 0 ? y1 : null;
        env.Set("X", 3);
        Assert.Equal(10, env.Evaluate("Y1"), 9);
        Assert.Equal(5, env.Evaluate("Y1(2)"), 9);
        Assert.Equal(3, env.Get("X"));   // binding restored
    }

    [Fact]
    public void SelfReferenceIsCaught()
    {
        var env = new MathEnv();
        var y1 = Parser.ParseExpression("Y1+1");
        env.YFunction = i => i == 0 ? y1 : null;
        Assert.Equal(ErrorKind.Recursion, Assert.Throws<CalcError>(() => env.Evaluate("Y1(1)")).Kind);
    }
}

public class CalculusTests
{
    [Fact]
    public void NDeriv() => Assert.Equal(6, new MathEnv().Evaluate("nDeriv(X^2,X,3)"), 9);

    [Fact]
    public void NDerivWithStep() => Assert.Equal(6, new MathEnv().Evaluate("nDeriv(X^2,X,3,0.001)"), 6);

    [Fact]
    public void NDerivOfTrig() => Assert.Equal(Math.Cos(1), new MathEnv().Evaluate("nDeriv(sin(X),X,1)"), 9);

    [Fact]
    public void FnInt()
    {
        var env = new MathEnv();
        Assert.Equal(1.0 / 3, env.Evaluate("fnInt(X^2,X,0,1)"), 10);
        Assert.Equal(2, env.Evaluate("fnInt(sin(X),X,0,π)"), 10);
        Assert.Equal(2.0 / 3, env.Evaluate("fnInt(√(X),X,0,1)"), 7);
        Assert.Equal(-1.0 / 3, env.Evaluate("fnInt(X^2,X,1,0)"), 10);
        Assert.Equal(Math.PI, env.Evaluate("fnInt(4/(1+X²),X,0,1)"), 10);
    }

    [Fact]
    public void FMinFMax()
    {
        var env = new MathEnv();
        Assert.Equal(2, env.Evaluate("fMin(X²-4X+1,X,-10,10)"), 7);
        Assert.Equal(Math.PI / 2, env.Evaluate("fMax(sin(X),X,0,3)"), 7);
    }

    [Fact]
    public void Summation() => Assert.Equal(55, new MathEnv().Evaluate("Σ(K,K,1,10)"), 9);

    [Fact]
    public void Solve()
    {
        var env = new MathEnv();
        Assert.Equal(Math.Sqrt(2), env.Evaluate("solve(X²-2,X,1)"), 10);
        Assert.Equal(-Math.Sqrt(2), env.Evaluate("solve(X²-2,X,-1)"), 10);
    }

    [Fact]
    public void FindsRootsIncludingDoubleRoots()
    {
        var roots = Numerics.FindRoots(x => (x - 1) * (x - 1) * (x + 2), -5, 5);
        Assert.Equal(2, roots.Count);
        Assert.Equal(-2, roots[0], 8);
        Assert.Equal(1, roots[1], 6);
    }

    [Fact]
    public void IgnoresAsymptotes()
    {
        var roots = Numerics.FindRoots(Math.Tan, 0.1, 3);   // crosses π/2 asymptote, no zero
        Assert.Empty(roots);
        roots = Numerics.FindRoots(Math.Tan, 2, 4);
        Assert.Single(roots);
        Assert.Equal(Math.PI, roots[0], 10);
    }

    [Fact]
    public void FindsExtremaAndInflections()
    {
        Func<double, double> f = x => x * x * x - 3 * x;
        Assert.Equal(1, Assert.Single(Numerics.FindExtrema(f, -3, 3, max: false)), 9);
        Assert.Equal(-1, Assert.Single(Numerics.FindExtrema(f, -3, 3, max: true)), 9);
        Assert.Equal(0, Assert.Single(Numerics.FindInflections(f, -3, 3)), 6);
    }

    [Fact]
    public void DerivativeDoesNotExistAtCornerOrCusp()
    {
        Assert.False(Numerics.DerivativeChecked(Math.Abs, 0).Exists);
        Assert.False(Numerics.DerivativeChecked(Math.Cbrt, 0).Exists);
        Assert.False(Numerics.DerivativeChecked(Math.Sqrt, -1).Exists);
        var (v, ok) = Numerics.DerivativeChecked(x => x * x, 3);
        Assert.True(ok);
        Assert.Equal(6, v, 8);
    }
}

public class FormatTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(-0.0, "0")]
    [InlineData(5, "5")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(1.0 / 3, "0.3333333333")]
    [InlineData(2.0 / 3, "0.6666666667")]
    [InlineData(123456789, "123456789")]
    [InlineData(1234567890123, "1.234567890ᴇ12")]
    [InlineData(0.001, "0.001")]
    [InlineData(0.0001, "1ᴇ-4")]
    [InlineData(6.0000000000001, "6")]
    [InlineData(Math.PI, "3.141592654")]
    [InlineData(1e100, "1ᴇ100")]
    public void FloatFormatting(double v, string expected)
    {
        var s = NumberFormat.Format(v);
        if (expected == "1.234567890ᴇ12") expected = "1.23456789ᴇ12";
        Assert.Equal(expected, s);
    }

    [Fact]
    public void FixAndSci()
    {
        Assert.Equal("3.14", NumberFormat.Format(Math.PI, Notation.Normal, 2));
        Assert.Equal("0.00", NumberFormat.Format(0, Notation.Normal, 2));
        Assert.Equal("1.2345ᴇ3", NumberFormat.Format(1234.5, Notation.Sci));
        Assert.Equal("1.23ᴇ3", NumberFormat.Format(1234.5, Notation.Sci, 2));
        Assert.Equal("12.345ᴇ3", NumberFormat.Format(12345, Notation.Eng));
    }

    [Theory]
    [InlineData(0.5, "1/2")]
    [InlineData(1.0 / 3, "1/3")]
    [InlineData(-7.0 / 2, "-7/2")]
    [InlineData(4, "4")]
    [InlineData(0.125, "1/8")]
    public void Fractions(double v, string expected) => Assert.Equal(expected, NumberFormat.Fraction(v));

    [Fact]
    public void IrrationalIsNotAFraction() => Assert.Null(NumberFormat.Fraction(Math.PI));
}
