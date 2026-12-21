using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Tangent.Core;

namespace Tangent.Views;

public abstract class View(Calculator c)
{
    protected readonly Calculator C = c;

    /// <summary>Shown in the status bar.</summary>
    public abstract string Title { get; }

    /// <summary>Whether menu picks (MATH, VARS…) paste here; otherwise they go to the home screen.</summary>
    public virtual bool AcceptsText => false;

    public virtual void OnShow() { }
    public virtual void OnHide() { }

    public abstract void Render(Gfx g, Rect r);

    /// <summary>Returns false to let the calculator handle the key globally.</summary>
    public abstract bool Handle(KeyAction a);

    public virtual void Insert(string text) => Handle(KeyAction.Txt(text));

    public virtual void MouseDown(Point p, MouseButton button, int clicks) { }
    public virtual void MouseMove(Point p) { }
    public virtual void MouseUp(Point p, MouseButton button) { }
    public virtual void Wheel(Point p, int delta) { }

    /// <summary>Draws a wrapped editable line and its cursor. Returns the height used.</summary>
    protected double DrawEditor(Gfx g, LineEditor ed, double x, double y, double width, bool active, Brush? brush = null)
    {
        string text = ed.Text;
        var rows = g.Wrap(text, width);
        int ci = ed.CursorChar;
        for (int i = 0; i < rows.Count; i++)
        {
            var (start, len) = rows[i];
            double top = y + i * g.LineH;
            if (len > 0) g.TextLine(text.Substring(start, len), x, top, brush ?? g.T.Text);
            bool caretHere = ci >= start && (ci < start + len || i == rows.Count - 1);
            if (active && caretHere && C.CursorOn)
                g.Caret(x + g.StrW(text, start, ci - start), top, C.CursorKind);
        }
        return rows.Count * g.LineH;
    }

    protected static double EditorHeight(Gfx g, LineEditor ed, double width) => g.Wrap(ed.Text, width).Count * g.LineH;
}
