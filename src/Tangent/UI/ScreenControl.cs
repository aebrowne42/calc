using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Tangent.Core;

namespace Tangent.UI;

/// <summary>The calculator's display. All drawing is done by the current view; this element hosts it and forwards the mouse.</summary>
public sealed class ScreenControl : FrameworkElement
{
    private readonly Calculator _calc;

    public ScreenControl(Calculator calc)
    {
        _calc = calc;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _calc.Render(dc, RenderSize, dpi);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (_calc.Menu is not null || _calc.Error is not null) return;
        CaptureMouse();
        _calc.Current.MouseDown(e.GetPosition(this), e.ChangedButton, e.ClickCount);
        _calc.Invalidate();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed) return;
        _calc.Current.MouseMove(e.GetPosition(this));
        _calc.Invalidate();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        _calc.Current.MouseUp(e.GetPosition(this), e.ChangedButton);
        _calc.Invalidate();
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _calc.Current.Wheel(e.GetPosition(this), e.Delta);
        _calc.Invalidate();
        e.Handled = true;
    }
}
