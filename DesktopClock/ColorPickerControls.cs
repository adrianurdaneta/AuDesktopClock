using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopClock;

/// <summary>
/// The large field of the color picker: more color to the right, darker toward the bottom.
/// </summary>
public sealed class SaturationValuePad : FrameworkElement
{
    private static readonly Brush DarkenBrush = CreateDarkenBrush();
    private static readonly Pen HandleLight = CreatePen(Brushes.White, 2);
    private static readonly Pen HandleDark = CreatePen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 1);
    private double _hue, _saturation, _value;

    public SaturationValuePad()
    {
        Cursor = Cursors.Cross;
    }

    /// <summary>
    /// Raised with the new saturation and brightness while the user drags over the field.
    /// </summary>
    public event Action<double, double> Picked;

    public void SetColor(double hue, double saturation, double value)
    {
        _hue = hue;
        _saturation = saturation;
        _value = value;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.PushClip(new RectangleGeometry(box, 8, 8));
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, Hsv.ToColor(_hue, 1, 1), 0), null, box);
        dc.DrawRectangle(DarkenBrush, null, box);
        dc.Pop();

        const double radius = 7;
        var point = new Point(
            Math.Clamp(_saturation * ActualWidth, radius + 1, Math.Max(radius + 1, ActualWidth - radius - 1)),
            Math.Clamp((1 - _value) * ActualHeight, radius + 1, Math.Max(radius + 1, ActualHeight - radius - 1)));
        dc.DrawEllipse(new SolidColorBrush(Hsv.ToColor(_hue, _saturation, _value)), HandleLight, point, radius, radius);
        dc.DrawEllipse(null, HandleDark, point, radius + 1.5, radius + 1.5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        CaptureMouse();
        Pick(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
            Pick(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Pick(Point point)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        Picked?.Invoke(Math.Clamp(point.X / ActualWidth, 0, 1), 1 - Math.Clamp(point.Y / ActualHeight, 0, 1));
    }

    private static Brush CreateDarkenBrush()
    {
        var brush = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90);
        brush.Freeze();
        return brush;
    }

    private static Pen CreatePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}

/// <summary>
/// The rainbow strip of the color picker that chooses the hue.
/// </summary>
public sealed class HueBar : FrameworkElement
{
    private static readonly Brush Rainbow = CreateRainbow();
    private static readonly Pen Handle = CreateHandlePen();
    private double _hue;

    public HueBar()
    {
        Cursor = Cursors.Hand;
    }

    /// <summary>
    /// Raised with the new hue (0-360) while the user drags along the strip.
    /// </summary>
    public event Action<double> Picked;

    public void SetHue(double hue)
    {
        _hue = hue;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRoundedRectangle(Rainbow, null, box, ActualHeight / 2, ActualHeight / 2);

        var radius = (ActualHeight / 2) - 1;
        var x = radius + 1 + (_hue / 360 * Math.Max(0, ActualWidth - (2 * (radius + 1))));
        dc.DrawEllipse(new SolidColorBrush(Hsv.ToColor(_hue, 1, 1)), Handle, new Point(x, ActualHeight / 2), radius, radius);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        CaptureMouse();
        Pick(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
            Pick(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Pick(Point point)
    {
        var radius = (ActualHeight / 2) - 1;
        var span = Math.Max(1, ActualWidth - (2 * (radius + 1)));
        Picked?.Invoke(Math.Clamp((point.X - radius - 1) / span, 0, 1) * 360);
    }

    private static Brush CreateRainbow()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++)
            brush.GradientStops.Add(new GradientStop(Hsv.ToColor(i * 60, 1, 1), i / 6.0));

        brush.Freeze();
        return brush;
    }

    private static Pen CreateHandlePen()
    {
        var pen = new Pen(Brushes.White, 2);
        pen.Freeze();
        return pen;
    }
}
