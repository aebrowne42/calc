namespace Tangent.Core;

public enum Cmd
{
    Text,
    Up, Down, Left, Right, Enter, Clear, Del, Backspace, Ins, Home, End,
    YEdit, Window, Zoom, Trace, Graph,
    TblSet, Format, CalcMenu, Table,
    Mode, Quit, Math, Test, Vars, Catalog, Entry,
}

/// <summary>What a key does once 2nd/ALPHA have been resolved: a command, or text to insert.</summary>
/// <param name="AutoAns">Operator keys at the start of an empty line insert "Ans" first, as on a handheld.</param>
public readonly record struct KeyAction(Cmd Cmd, string? Text = null, bool AutoAns = false)
{
    public static KeyAction Txt(string text, bool autoAns = false) => new(Cmd.Text, text, autoAns);
    public static implicit operator KeyAction(Cmd c) => new(c);
    public bool IsText => Cmd == Cmd.Text;
    public bool IsArrow => Cmd is Cmd.Up or Cmd.Down or Cmd.Left or Cmd.Right;
}
