namespace Tangent.Engine;

/// <summary>
/// Recursive-descent parser. Precedence, low to high:
///   or/xor · and · relations · + − · × ÷ (incl. implicit) · unary − · nPr nCr ˣ√ · ^ (right-assoc) · postfix ! ² ³ ⁻¹ ° · primary.
/// Like a handheld, missing closing parentheses at the end of a line are allowed: "sin(π/2" is fine.
/// </summary>
public sealed class Parser
{
    private static readonly Dictionary<string, (int Min, int Max)> Arity = new()
    {
        ["log"] = (1, 2), ["logBASE"] = (2, 2), ["round"] = (1, 2), ["min"] = (2, 99), ["max"] = (2, 99),
        ["gcd"] = (2, 2), ["lcm"] = (2, 2), ["remainder"] = (2, 2), ["randInt"] = (2, 2),
        ["nDeriv"] = (3, 4), ["fnInt"] = (4, 5), ["fMin"] = (4, 4), ["fMax"] = (4, 4), ["sum"] = (4, 5), ["solve"] = (3, 5),
    };

    private static readonly HashSet<string> Bound = ["nDeriv", "fnInt", "fMin", "fMax", "sum", "solve"];

    private readonly List<Token> _t;
    private int _p;

    private Parser(string src) => _t = Lexer.Tokenize(src);

    private Token Cur => _t[_p];

    public static Node ParseExpression(string src)
    {
        var p = new Parser(src);
        if (p.Cur.Kind == TokKind.End) throw new CalcError(ErrorKind.Syntax, 0);
        var n = p.Or();
        if (p.Cur.Kind != TokKind.End) throw new CalcError(ErrorKind.Syntax, p.Cur.Pos);
        return n;
    }

    public static Statement ParseStatement(string src)
    {
        var p = new Parser(src);
        if (p.Cur.Kind == TokKind.End) throw new CalcError(ErrorKind.Syntax, 0);
        var expr = p.Or();
        string? convert = null, target = null;

        if (p.Cur.Kind == TokKind.Convert)
        {
            convert = p.Cur.Text;
            p._p++;
        }
        if (p.Cur.Kind == TokKind.Store)
        {
            p._p++;
            var t = p.Cur;
            if (t.Kind != TokKind.Var || t.Text == "Ans") throw new CalcError(ErrorKind.Syntax, t.Pos);
            target = t.Text;
            p._p++;
        }
        if (convert is null && p.Cur.Kind == TokKind.Convert)
        {
            convert = p.Cur.Text;
            p._p++;
        }
        if (p.Cur.Kind != TokKind.End) throw new CalcError(ErrorKind.Syntax, p.Cur.Pos);
        return new Statement { Expr = expr, StoreTarget = target, Convert = convert };
    }

    private bool IsOp(params string[] ops) => Cur.Kind == TokKind.Op && ops.Contains(Cur.Text);

    private Node Or()
    {
        var l = And();
        while (IsOp("or", "xor"))
        {
            var t = Cur; _p++;
            l = new BinaryNode(t.Text, l, And()) { Pos = t.Pos };
        }
        return l;
    }

    private Node And()
    {
        var l = Rel();
        while (IsOp("and"))
        {
            var t = Cur; _p++;
            l = new BinaryNode(t.Text, l, Rel()) { Pos = t.Pos };
        }
        return l;
    }

    private Node Rel()
    {
        var l = Add();
        while (IsOp("=", "≠", "<", ">", "≤", "≥"))
        {
            var t = Cur; _p++;
            l = new BinaryNode(t.Text, l, Add()) { Pos = t.Pos };
        }
        return l;
    }

    private Node Add()
    {
        var l = Mul();
        while (IsOp("+", "-"))
        {
            var t = Cur; _p++;
            l = new BinaryNode(t.Text, l, Mul()) { Pos = t.Pos };
        }
        return l;
    }

    private Node Mul()
    {
        var l = Unary();
        while (true)
        {
            if (IsOp("*", "/"))
            {
                var t = Cur; _p++;
                l = new BinaryNode(t.Text, l, Unary()) { Pos = t.Pos };
            }
            else if (StartsOperand(Cur))
            {
                // Implicit multiplication: 2X, 3(4), Xsin(X), 2π
                int pos = Cur.Pos;
                l = new BinaryNode("*", l, Combo()) { Pos = pos };
            }
            else return l;
        }
    }

    private static bool StartsOperand(Token t) => t.Kind is TokKind.Number or TokKind.Var or TokKind.Const
        or TokKind.Func or TokKind.YRef or TokKind.LParen;

    private Node Unary()
    {
        if (IsOp("-"))
        {
            var t = Cur; _p++;
            return new NegNode(Unary()) { Pos = t.Pos };
        }
        return Combo();
    }

    private Node Combo()
    {
        var l = Pow();
        while (IsOp("nPr", "nCr", "xroot"))
        {
            var t = Cur; _p++;
            l = new BinaryNode(t.Text, l, Pow()) { Pos = t.Pos };
        }
        return l;
    }

    private Node Pow()
    {
        var b = Postfix();
        if (IsOp("^"))
        {
            var t = Cur; _p++;
            return new BinaryNode("^", b, Unary()) { Pos = t.Pos };
        }
        return b;
    }

    private Node Postfix()
    {
        var n = Primary();
        while (Cur.Kind == TokKind.Postfix)
        {
            var t = Cur; _p++;
            n = new PostfixNode(t.Text, n) { Pos = t.Pos };
        }
        return n;
    }

    private void ExpectClose()
    {
        if (Cur.Kind == TokKind.RParen) { _p++; return; }
        if (Cur.Kind is TokKind.End or TokKind.Store or TokKind.Convert) return;   // implicit close
        throw new CalcError(ErrorKind.Syntax, Cur.Pos);
    }

    private Node Primary()
    {
        var t = Cur;
        switch (t.Kind)
        {
            case TokKind.Number:
                _p++;
                return new NumNode(t.Number) { Pos = t.Pos };
            case TokKind.Var:
                _p++;
                return new VarNode(t.Text) { Pos = t.Pos };
            case TokKind.Const:
                _p++;
                return new ConstNode(t.Text) { Pos = t.Pos };
            case TokKind.YRef:
            {
                _p++;
                Node? arg = null;
                if (Cur.Kind == TokKind.LParen)
                {
                    _p++;
                    arg = Or();
                    ExpectClose();
                }
                return new YRefNode(t.Index, arg) { Pos = t.Pos };
            }
            case TokKind.LParen:
            {
                _p++;
                var e = Or();
                ExpectClose();
                return e;
            }
            case TokKind.Func:
                _p++;
                return Call(t);
            default:
                throw new CalcError(ErrorKind.Syntax, t.Pos);
        }
    }

    private Node Call(Token fn)
    {
        var args = new List<Node>();
        if (Cur.Kind != TokKind.RParen && Cur.Kind != TokKind.End)
        {
            args.Add(Or());
            while (Cur.Kind == TokKind.Comma)
            {
                _p++;
                args.Add(Or());
            }
        }
        ExpectClose();

        var (min, max) = Arity.TryGetValue(fn.Text, out var ar) ? ar : (1, 1);
        if (args.Count < min || args.Count > max) throw new CalcError(ErrorKind.Argument, fn.Pos);

        if (Bound.Contains(fn.Text))
        {
            if (args[1] is not VarNode v || v.Name is "Ans" || Lexer.WindowVars.Contains(v.Name))
                throw new CalcError(ErrorKind.Syntax, args[1].Pos);
            return new BoundCallNode(fn.Text, args[0], v.Name, [.. args.Skip(2)]) { Pos = fn.Pos };
        }
        return new CallNode(fn.Text, [.. args]) { Pos = fn.Pos };
    }
}
