namespace Tangent.Engine;

public enum ErrorKind
{
    Syntax,
    Domain,
    DivideByZero,
    NonReal,
    Undefined,
    Argument,
    Overflow,
    TolNotMet,
    NoSignChange,
    Recursion,
    Invalid,
    WindowRange,
}

/// <summary>A calculator error, reported the way a handheld would ("ERR:SYNTAX").</summary>
public sealed class CalcError : Exception
{
    public ErrorKind Kind { get; }

    /// <summary>Character offset in the source text where the error was detected, or -1.</summary>
    public int Position { get; }

    public CalcError(ErrorKind kind, int position = -1) : base(Describe(kind))
    {
        Kind = kind;
        Position = position;
    }

    public string Title => "ERR:" + Describe(Kind);

    public static string Describe(ErrorKind kind) => kind switch
    {
        ErrorKind.Syntax => "SYNTAX",
        ErrorKind.Domain => "DOMAIN",
        ErrorKind.DivideByZero => "DIVIDE BY 0",
        ErrorKind.NonReal => "NONREAL ANSWER",
        ErrorKind.Undefined => "UNDEFINED",
        ErrorKind.Argument => "ARGUMENT",
        ErrorKind.Overflow => "OVERFLOW",
        ErrorKind.TolNotMet => "TOL NOT MET",
        ErrorKind.NoSignChange => "NO SIGN CHANGE",
        ErrorKind.Recursion => "RECURSION",
        ErrorKind.Invalid => "INVALID",
        ErrorKind.WindowRange => "WINDOW RANGE",
        _ => kind.ToString().ToUpperInvariant(),
    };
}
