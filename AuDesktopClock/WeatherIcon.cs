using System.Windows;
using System.Windows.Media;

namespace FlipClock;

/// <summary>
/// Crisp 32x32 vector weather icon rendered directly with WPF shapes for sharp scaling at any clock size.
/// </summary>
internal sealed class WeatherIcon : FrameworkElement
{
    private static readonly Brush SunBrush = CreateFrozenBrush(Color.FromRgb(0xF6, 0xC4, 0x45));
    private static readonly Pen SunRayPen = CreateFrozenPen(SunBrush, 2.0);
    private static readonly Brush MoonBrush = CreateFrozenBrush(Color.FromRgb(0xE8, 0xDF, 0xB5));
    private static readonly Brush CloudBrush = CreateFrozenBrush(Color.FromRgb(0xE6, 0xEA, 0xEF));
    private static readonly Brush DarkCloudBrush = CreateFrozenBrush(Color.FromRgb(0xB8, 0xC2, 0xCC));
    private static readonly Pen RainPen = CreateFrozenPen(CreateFrozenBrush(Color.FromRgb(0x64, 0xB5, 0xF6)), 2.0);
    private static readonly Pen FogPen = CreateFrozenPen(CreateFrozenBrush(Color.FromRgb(0xC6, 0xCF, 0xD8)), 2.2);
    private static readonly Brush SnowBrush = CreateFrozenBrush(Color.FromRgb(0xE3, 0xF2, 0xFD));
    private static readonly Brush BoltBrush = CreateFrozenBrush(Color.FromRgb(0xFF, 0xD5, 0x4F));

    private WeatherIconKind _kind = WeatherIconKind.ClearDay;

    public WeatherIcon()
    {
        Width = 32;
        Height = 32;
        IsHitTestVisible = false;
    }

    public WeatherIconKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value)
                return;
            _kind = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        switch (_kind)
        {
            case WeatherIconKind.ClearDay:
                DrawSun(dc, new Point(16, 16), 6.5, 11.5);
                break;

            case WeatherIconKind.ClearNight:
                DrawMoon(dc, new Point(16, 16), 9.5);
                break;

            case WeatherIconKind.PartlyCloudyDay:
                DrawSun(dc, new Point(21, 11), 4.5, 8.2);
                DrawCloud(dc, CloudBrush, offsetY: 4);
                break;

            case WeatherIconKind.PartlyCloudyNight:
                DrawMoon(dc, new Point(21, 11), 6.2);
                DrawCloud(dc, CloudBrush, offsetY: 4);
                break;

            case WeatherIconKind.Cloudy:
                DrawCloud(dc, CloudBrush, offsetY: 2);
                break;

            case WeatherIconKind.Fog:
                DrawCloud(dc, DarkCloudBrush, offsetY: -1);
                dc.DrawLine(FogPen, new Point(6, 24), new Point(26, 24));
                dc.DrawLine(FogPen, new Point(9, 28), new Point(23, 28));
                break;

            case WeatherIconKind.Rain:
                DrawCloud(dc, DarkCloudBrush, offsetY: -2);
                dc.DrawLine(RainPen, new Point(10, 22), new Point(8, 28));
                dc.DrawLine(RainPen, new Point(16, 22), new Point(14, 28));
                dc.DrawLine(RainPen, new Point(22, 22), new Point(20, 28));
                break;

            case WeatherIconKind.Snow:
                DrawCloud(dc, DarkCloudBrush, offsetY: -2);
                dc.DrawEllipse(SnowBrush, null, new Point(10, 25), 1.8, 1.8);
                dc.DrawEllipse(SnowBrush, null, new Point(16, 27), 1.8, 1.8);
                dc.DrawEllipse(SnowBrush, null, new Point(22, 25), 1.8, 1.8);
                break;

            case WeatherIconKind.Storm:
                DrawCloud(dc, DarkCloudBrush, offsetY: -2);
                var bolt = StreamGeometryFromPoints(
                    new Point(17, 19),
                    new Point(12, 25),
                    new Point(16, 25),
                    new Point(13, 31),
                    new Point(21, 23),
                    new Point(17, 23));
                dc.DrawGeometry(BoltBrush, null, bolt);
                break;
        }
    }

    private static void DrawSun(DrawingContext dc, Point center, double r, double rayOuter)
    {
        dc.DrawEllipse(SunBrush, null, center, r, r);
        for (int i = 0; i < 8; i++)
        {
            double angle = i * Math.PI / 4;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            dc.DrawLine(
                SunRayPen,
                new Point(center.X + cos * (r + 2), center.Y + sin * (r + 2)),
                new Point(center.X + cos * rayOuter, center.Y + sin * rayOuter));
        }
    }

    private static void DrawMoon(DrawingContext dc, Point center, double r)
    {
        var outer = new EllipseGeometry(center, r, r);
        var cutout = new EllipseGeometry(new Point(center.X + r * 0.42, center.Y - r * 0.25), r * 0.85, r * 0.85);
        var crescent = Geometry.Combine(outer, cutout, GeometryCombineMode.Exclude, null);
        dc.DrawGeometry(MoonBrush, null, crescent);
    }

    private static void DrawCloud(DrawingContext dc, Brush brush, double offsetY)
    {
        var baseRect = new RectangleGeometry(new Rect(6, 13 + offsetY, 20, 8), 4, 4);
        var leftPuff = new EllipseGeometry(new Point(11.5, 13.5 + offsetY), 5.2, 5.2);
        var midPuff = new EllipseGeometry(new Point(17.5, 11.5 + offsetY), 6.2, 6.2);
        var rightPuff = new EllipseGeometry(new Point(22.5, 14.5 + offsetY), 4.2, 4.2);

        var combined = Geometry.Combine(baseRect, leftPuff, GeometryCombineMode.Union, null);
        combined = Geometry.Combine(combined, midPuff, GeometryCombineMode.Union, null);
        combined = Geometry.Combine(combined, rightPuff, GeometryCombineMode.Union, null);
        dc.DrawGeometry(brush, null, combined);
    }

    private static StreamGeometry StreamGeometryFromPoints(params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: true, isClosed: true);
            for (int i = 1; i < pts.Length; i++)
                ctx.LineTo(pts[i], isStroked: false, isSmoothJoin: false);
        }
        geo.Freeze();
        return geo;
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static Pen CreateFrozenPen(Brush brush, double thickness)
    {
        var p = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }
}
