using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FlipClock;

/// <summary>Small caps label with letter spacing (WPF has no letter-spacing for text blocks).</summary>
internal sealed class SpacedText : FrameworkElement
{
    private readonly double _size, _spacing;
    private Brush _brush;
    private string _text = "";
    private Geometry _geo = Geometry.Empty;

    public SpacedText(double size, double spacing, Brush brush)
    {
        _size = size;
        _spacing = spacing;
        _brush = brush;
        IsHitTestVisible = false;
        CacheMode = Look.Cache;
        CapHeight = Make("H").BuildGeometry(new Point(0, 0)).Bounds.Height;
    }

    public double TextWidth { get; private set; }
    public double CapHeight { get; }

    public Brush Brush
    {
        get => _brush;
        set
        {
            if (ReferenceEquals(_brush, value)) return;
            _brush = value;
            InvalidateVisual();
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            Rebuild();
            InvalidateVisual();
        }
    }

    private FormattedText Make(string s) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        Look.LabelFace, _size, Brushes.White, 1.0);

    private void Rebuild()
    {
        double capTop = Make("H").BuildGeometry(new Point(0, 0)).Bounds.Top;
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        double x = 0;
        foreach (char c in _text)
        {
            var ft = Make(c.ToString());
            if (c != ' ') group.Children.Add(ft.BuildGeometry(new Point(x, -capTop)));
            x += ft.WidthIncludingTrailingWhitespace + _spacing;
        }
        TextWidth = Math.Max(0, x - _spacing);
        group.Freeze();
        _geo = group;
    }

    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(_brush, null, _geo);
}

/// <summary>The pin in the header: lit amber and upright when the clock stays on top.</summary>
internal sealed class PinButton : FrameworkElement
{
    public const double Box = 26;

    // Pin outline after the Lucide "pin" icon (ISC licence), 24 x 24 grid.
    private static readonly Geometry Icon = Geometry.Parse(
        "M12,17 v5 M9,10.76 a2,2 0 0 1 -1.11,1.79 l-1.78,0.9 A2,2 0 0 0 5,15.24 V16 a1,1 0 0 0 1,1 h12 " +
        "a1,1 0 0 0 1,-1 v-0.76 a2,2 0 0 0 -1.11,-1.79 l-1.78,-0.9 A2,2 0 0 1 15,10.76 V7 a1,1 0 0 1 1,-1 " +
        "a2,2 0 0 0 0,-4 H8 a2,2 0 0 0 0,4 a1,1 0 0 1 1,1 z");

    private bool _on, _hover;

    public PinButton()
    {
        Width = Height = Box;
        ToolTip = "Always on top";
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    public bool On
    {
        get => _on;
        set { _on = value; ToolTip = value ? "Always on top: on" : "Always on top: off"; InvalidateVisual(); }
    }

    public bool Hover
    {
        get => _hover;
        set { if (_hover != value) { _hover = value; InvalidateVisual(); } }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var t = Look.T;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Box, Box)); // click area
        double c = Box / 2;
        if (_on) dc.DrawEllipse(t.PinGlow, null, new Point(c, c), 15, 15);

        const double k = 0.6;
        dc.PushTransform(new TranslateTransform(c, c));
        dc.PushTransform(new RotateTransform(_on ? 0 : 45));
        dc.PushTransform(new ScaleTransform(k, k));
        dc.PushTransform(new TranslateTransform(-12, -12));
        dc.DrawGeometry(_on ? t.PinOnFill : null, _on ? t.PinOn : _hover ? t.PinOffHover : t.PinOff, Icon);
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
    }
}

/// <summary>The bell in the header: dim when the alarm is off, amber when it is set, glowing while it rings or is being set.</summary>
internal sealed class BellButton : FrameworkElement
{
    public const double Box = 26;

    // Bell outline after the Lucide "bell" icon (ISC licence), 24 x 24 grid.
    private static readonly Geometry Icon = Geometry.Parse(
        "M10.268,21 a2,2 0 0 0 3.464,0 M3.262,15.326 A1,1 0 0 0 4,17 h16 a1,1 0 0 0 0.74,-1.673 " +
        "C19.41,13.956 18,12.499 18,8 A6,6 0 0 0 6,8 c0,4.499 -1.411,5.956 -2.738,7.326");

    private bool _armed, _lit, _hover;

    public BellButton()
    {
        Width = Height = Box;
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    public bool Armed { get => _armed; set { _armed = value; InvalidateVisual(); } }
    public bool Lit { get => _lit; set { if (_lit != value) { _lit = value; InvalidateVisual(); } } }
    public bool Hover { get => _hover; set { if (_hover != value) { _hover = value; InvalidateVisual(); } } }

    protected override void OnRender(DrawingContext dc)
    {
        var t = Look.T;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Box, Box)); // click area
        double c = Box / 2;
        bool red = Look.AlarmFlash; // ringing: red with the digits
        if (red) dc.DrawEllipse(Look.AlarmGlow, null, new Point(c, c), 16, 16);
        else if (_lit) dc.DrawEllipse(t.PinGlow, null, new Point(c, c), 15, 15);

        const double k = 0.6;
        bool on = _armed || _lit;
        dc.PushTransform(new TranslateTransform(c, c));
        dc.PushTransform(new ScaleTransform(k, k));
        dc.PushTransform(new TranslateTransform(-12, -12));
        if (red) dc.DrawGeometry(Look.AlarmFill, Look.AlarmPen, Icon);
        else dc.DrawGeometry(on ? t.PinOnFill : null, on ? t.PinOn : _hover ? t.PinOffHover : t.PinOff, Icon);
        dc.Pop(); dc.Pop(); dc.Pop();
    }
}

/// <summary>A small labelled button in the header, shown while the alarm time is being set.</summary>
internal sealed class HeaderButton : FrameworkElement
{
    public const double H = 20;
    private readonly string _text;
    private readonly bool _primary;
    private bool _hover;

    public HeaderButton(string text, double width, bool primary)
    {
        _text = text;
        _primary = primary;
        Width = width;
        Height = H;
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    public bool Hover { get => _hover; set { if (_hover != value) { _hover = value; InvalidateVisual(); } } }

    protected override void OnRender(DrawingContext dc)
    {
        var t = Look.T;
        var box = new Rect(0.5, 0.5, Width - 1, H - 1);
        Brush ink;
        if (_primary)
        {
            // the one to press: filled amber, dark lettering
            dc.DrawRoundedRectangle(t.Weekday, null, box, 5, 5);
            if (_hover) dc.DrawRoundedRectangle(Look.Solid(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), null, box, 5, 5);
            ink = t.OnAccent;
        }
        else
        {
            var line = _hover ? t.PinOffHover.Brush : t.PinOff.Brush;
            dc.DrawRoundedRectangle(Brushes.Transparent, new Pen(line, 1), box, 5, 5);
            ink = _hover ? t.PinOffHover.Brush : t.Date;
        }

        var ft = new FormattedText(_text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Look.LabelFace, 10.5, ink, 1.0);
        var g = ft.BuildGeometry(new Point(0, 0));
        var b = g.Bounds;
        dc.PushTransform(new TranslateTransform((Width - b.Width) / 2 - b.X, (H - b.Height) / 2 - b.Y));
        dc.DrawGeometry(ink, null, g);
        dc.Pop();
    }
}

/// <summary>A small arrow above or below a card: "click here to go up / down". Shown while setting the alarm.</summary>
internal sealed class SetArrow : FrameworkElement
{
    private readonly bool _up;

    public SetArrow(bool up)
    {
        _up = up;
        Width = 14;
        Height = 8;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var pen = Look.T.CardAccent; // amber, round ends
        if (_up) { dc.DrawLine(pen, new Point(1, 7), new Point(7, 1)); dc.DrawLine(pen, new Point(7, 1), new Point(13, 7)); }
        else { dc.DrawLine(pen, new Point(1, 1), new Point(7, 7)); dc.DrawLine(pen, new Point(7, 7), new Point(13, 1)); }
    }
}

/// <summary>Six dots in the lower right corner: the handle for scaling. Shown while the mouse is over the clock.</summary>
internal sealed class Grip : FrameworkElement
{
    public const double Box = 12;

    public Grip()
    {
        Width = Height = Box;
        Opacity = 0;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double step = 4.4, r = 1.05;
        for (int row = 0; row < 3; row++)
        {
            for (int col = 2 - row; col < 3; col++)
                dc.DrawEllipse(Look.T.GripDot, null, new Point(1.4 + col * step, 1.4 + row * step), r, r);
        }
    }
}

/// <summary>The body of the clock: matt black housing with a recessed slot for the flap modules.</summary>
internal sealed class HousingVisual : FrameworkElement
{
    private static readonly Brush Grain = MakeGrain();
    private readonly Rect _body, _slot;
    private readonly double _radius, _slotRadius;

    public HousingVisual(Rect body, Rect slot, double radius = 16, double slotRadius = 11)
    {
        _body = body;
        _slot = slot;
        _radius = radius;
        _slotRadius = slotRadius;
        IsHitTestVisible = false;
        CacheMode = Look.Cache;
    }

    /// <summary>Fine noise, like powder-coated metal. Very low contrast on purpose.</summary>
    private static Brush MakeGrain()
    {
        const int n = 128;
        var px = new byte[n * n * 4];
        var rnd = new Random(7);
        for (int i = 0; i < n * n; i++)
        {
            byte a = (byte)rnd.Next(0, 13);
            byte v = rnd.Next(2) == 0 ? (byte)0 : a; // premultiplied: black or white speck
            px[i * 4] = v; px[i * 4 + 1] = v; px[i * 4 + 2] = v; px[i * 4 + 3] = a;
        }
        var bmp = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, px, n * 4);
        bmp.Freeze();
        var brush = new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, n * 0.5, n * 0.5),
            Stretch = Stretch.Fill,
        };
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double r = _radius;
        var t = Look.T;

        // body
        dc.DrawRoundedRectangle(t.Body, null, _body, r, r);
        dc.DrawRoundedRectangle(Grain, null, _body, r, r);

        // bevel: light along the top edge, a faint return at the bottom
        var inner = Rect.Inflate(_body, -0.75, -0.75);
        dc.DrawRoundedRectangle(null, t.Bevel, inner, r - 0.75, r - 0.75);
        dc.DrawRoundedRectangle(null, t.Outline, Rect.Inflate(_body, 0.2, 0.2), r + 0.2, r + 0.2);

        // recessed slot: dark at the top lip, a thin light line at the bottom lip
        dc.DrawRoundedRectangle(t.SlotFill, t.SlotEdge, _slot, _slotRadius, _slotRadius);
    }
}

/// <summary>The whole clock as one scalable drawing: shadow, housing, header line, flap modules.</summary>
internal sealed class ClockFace : Canvas
{
    private const double Gap = 8;      // between modules
    private double M = 40;             // room around the housing for its shadow
    private double Pad = 16;           // housing edge to modules
    private double HeadH = 38;         // header line above the modules (compact: just a narrow rim)

    /// <summary>
    /// Compact = cards only: no date line, no bell, no pin. For very small sizes, for example
    /// sitting on the taskbar. Everything else stays reachable through the right-click menu.
    /// </summary>
    public bool Compact { get; private set; }

    private readonly List<FlapModule> _digits = new();
    private FlapModule? _meridiem; // the AM/PM card, only on the 12-hour clock
    private SpacedText _weekday = null!, _date = null!, _alarmLabel = null!;
    private TextBlock? _weatherCityText, _weatherCondText, _weatherTempText, _weatherRangeText;
    private WeatherIcon? _weatherIcon;
    private TextBlock? _secondaryLabelText, _secondaryTimeText, _secondaryWeatherText;
    private WeatherIcon? _secondaryWeatherIcon;
    private WeatherSnapshot? _lastWeather, _lastSecondaryWeather;
    private bool _lastFahrenheit, _showSecondaryWeather;
    private string _lastSecondaryLabel = "UTC";
    private DateTime _lastSecondaryTime = DateTime.UtcNow;
    private double _dateTextScale = 1.0, _alarmTextScale = 1.0, _weatherTextScale = 1.0;
    private Brush? _dateTextBrush, _alarmTextBrush, _weatherTextBrush;
    private DateTime _lastTime = DateTime.Now;
    private PinButton _pin = null!;
    private BellButton _bell = null!;
    private Grip _grip = null!;
    private HousingVisual _housing = null!;
    private readonly List<Rect> _digitRects = new();
    private readonly List<ColonModule> _colons = new();
    private readonly List<FrameworkElement> _setOnly = new(); // shown only while the alarm is being set
    private HeaderButton _done = null!, _cancel = null!;
    private bool _started, _pinned, _alarmOn, _setMode;
    private string _alarmText = "";

    public ClockFace(bool seconds, bool compact = false, bool hour12 = false, bool showWeather = false, bool showSecondaryClock = false) =>
        Build(seconds, compact, hour12, showWeather, showSecondaryClock);

    public bool Seconds { get; private set; }

    /// <summary>12-hour clock: hours 1 to 12 and a card that shows AM or PM.</summary>
    public bool Hour12 { get; private set; }
    public bool ShowWeather { get; private set; }
    public bool ShowSecondaryClock { get; private set; }
    public CultureInfo DisplayCulture { get; private set; } = CultureInfo.CurrentCulture;
    public string? DateFormat { get; private set; }
    public double DesignW { get; private set; }

    public static double ComputeFooterHeight(bool compact, bool showWeather, bool showSecondaryClock)
    {
        if (compact) return 0;
        if (showWeather && showSecondaryClock) return 84;
        if (showWeather) return 48;
        if (showSecondaryClock) return 38;
        return 0;
    }

    public void SetTextStyles(
        double dateScale,
        string? dateColorHex,
        double alarmScale,
        string? alarmColorHex,
        double weatherScale,
        string? weatherColorHex)
    {
        _dateTextScale = double.IsNaN(dateScale) ? 1.0 : Math.Clamp(dateScale, 0.75, 1.4);
        _alarmTextScale = double.IsNaN(alarmScale) ? 1.0 : Math.Clamp(alarmScale, 0.75, 1.4);
        _weatherTextScale = double.IsNaN(weatherScale) ? 1.0 : Math.Clamp(weatherScale, 0.75, 1.4);

        _dateTextBrush = Hsv.TryHex(dateColorHex, out var dc) ? Look.Solid(dc) : null;
        _alarmTextBrush = Hsv.TryHex(alarmColorHex, out var ac) ? Look.Solid(ac) : null;
        _weatherTextBrush = Hsv.TryHex(weatherColorHex, out var wc) ? Look.Solid(wc) : null;

        Build(Seconds, Compact, Hour12, ShowWeather, ShowSecondaryClock);
        SetHeader(_lastTime);
    }

    public static CultureInfo ResolveCulture(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
            return CultureInfo.CurrentCulture;

        try { return CultureInfo.GetCultureInfo(cultureName.Trim()); }
        catch (CultureNotFoundException) { return CultureInfo.CurrentCulture; }
    }

    public static (string Primary, string Secondary) FormatHeaderDate(DateTime now, CultureInfo culture, string? dateFormat)
    {
        if (string.IsNullOrWhiteSpace(dateFormat))
            return (now.ToString("dddd", culture).ToUpper(culture), now.ToString("dd MMM", culture).ToUpper(culture));

        try
        {
            return (now.ToString(dateFormat.Trim(), culture).ToUpper(culture), "");
        }
        catch (FormatException)
        {
            return (now.ToString("dddd", culture).ToUpper(culture), now.ToString("dd MMM", culture).ToUpper(culture));
        }
    }

    public void SetDisplayCultureAndDateFormat(CultureInfo culture, string? dateFormat)
    {
        DisplayCulture = culture ?? CultureInfo.CurrentCulture;
        DateFormat = string.IsNullOrWhiteSpace(dateFormat) ? null : dateFormat.Trim();
        SetHeader(_lastTime);
        ApplyWeatherVisuals();
    }
    public double DesignH { get; private set; }
    public Rect Housing { get; private set; }
    public Rect PinRect { get; private set; }

    public bool Pinned
    {
        get => _pinned;
        set
        {
            _pinned = value;
            _pin.On = value;
        }
    }

    /// <summary>(Re)build every part in the current colours. Called at start and when an option changes.</summary>
    public void Build(bool seconds, bool compact = false, bool? hour12 = null, bool? showWeather = null, bool? showSecondaryClock = null)
    {
        Seconds = seconds;
        Compact = compact;
        Hour12 = hour12 ?? Hour12;
        ShowWeather = showWeather ?? ShowWeather;
        ShowSecondaryClock = showSecondaryClock ?? ShowSecondaryClock;
        _meridiem = null;
        _weatherCityText = _weatherCondText = _weatherTempText = _weatherRangeText = null;
        _weatherIcon = null;
        _secondaryLabelText = _secondaryTimeText = _secondaryWeatherText = null;
        _secondaryWeatherIcon = null;
        M = compact ? 14 : 40;
        Pad = compact ? 9 : 16;
        HeadH = compact ? 9 : 38;
        double footerH = ComputeFooterHeight(compact, ShowWeather, ShowSecondaryClock);
        Children.Clear();
        _digits.Clear();
        _started = false;

        var theme = Look.T;
        _weekday = new SpacedText(12.5 * _dateTextScale, 2.6 * _dateTextScale, _dateTextBrush ?? theme.Weekday);
        _date = new SpacedText(12.5 * _dateTextScale, 2.6 * _dateTextScale, _dateTextBrush ?? theme.Date);
        _alarmLabel = new SpacedText(12.5 * _alarmTextScale, 2.2 * _alarmTextScale, _alarmTextBrush ?? theme.Weekday);
        _pin = new PinButton { On = _pinned };
        _bell = new BellButton { Armed = _alarmOn };
        _grip = new Grip();
        _digitRects.Clear();
        _colons.Clear();
        _setOnly.Clear();
        _setMode = false;

        int n = seconds ? 6 : 4, colons = seconds ? 2 : 1;
        double rowW = n * Look.ModW + colons * Look.ColonW + (n + colons - 1) * Gap;
        if (Hour12) rowW += Gap + Look.MeridiemW;
        double hw = rowW + 2 * Pad, hh = HeadH + Look.ModH + Pad + footerH;

        DesignW = hw + 2 * M;
        DesignH = hh + 2 * M;
        Width = DesignW;
        Height = DesignH;
        Housing = new Rect(M, M, hw, hh);

        Children.Add(new Image
        {
            Source = ShadowImage(),
            Width = DesignW,
            Height = DesignH,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
        });

        double rim = compact ? 4 : 5;
        var slot = new Rect(M + Pad - rim, M + HeadH - rim, rowW + 2 * rim, Look.ModH + 2 * rim);
        _housing = new HousingVisual(Housing, slot, compact ? 11 : 16, compact ? 8 : 11);
        Children.Add(_housing);

        double headMid = M + 4 + (HeadH - 5) / 2;
        PinRect = BellRect = DoneRect = CancelRect = Rect.Empty;
        if (!compact)
        {
            // header line: weekday in amber, date in soft white, pin on the right
            Children.Add(_weekday);
            Children.Add(_date);
            SetLeft(_weekday, M + Pad + 1);
            SetTop(_weekday, headMid - _weekday.CapHeight / 2);
            SetTop(_date, headMid - _date.CapHeight / 2);
            PlaceDate();

            Children.Add(_pin);
            PinRect = new Rect(M + hw - Pad - PinButton.Box + 5, headMid - PinButton.Box / 2, PinButton.Box, PinButton.Box);
            SetLeft(_pin, PinRect.X);
            SetTop(_pin, PinRect.Y);

            // the alarm bell sits left of the pin, the alarm time left of the bell
            Children.Add(_bell);
            BellRect = new Rect(PinRect.X - BellButton.Box + 2, PinRect.Y, BellButton.Box, BellButton.Box);
            SetLeft(_bell, BellRect.X);
            SetTop(_bell, BellRect.Y);
            Children.Add(_alarmLabel);
            SetTop(_alarmLabel, headMid - _alarmLabel.CapHeight / 2);
            PlaceAlarmLabel();
        }

        double x = M + Pad, y = M + HeadH;
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && i % 2 == 0)
            {
                var colon = new ColonModule();
                _colons.Add(colon);
                Children.Add(colon);
                SetLeft(colon, x);
                SetTop(colon, y);
                x += Look.ColonW + Gap;
            }
            var m = new FlapModule();
            Children.Add(m);
            SetLeft(m, x);
            SetTop(m, y);
            _digits.Add(m);
            _digitRects.Add(new Rect(x, y, Look.ModW, Look.ModH));
            x += Look.ModW + Gap;
        }
        if (Hour12)
        {
            _meridiem = FlapModule.Meridiem();
            Children.Add(_meridiem);
            SetLeft(_meridiem, x);
            SetTop(_meridiem, y);
        }

        // Shown only while the alarm time is being set: Done and Cancel where bell and pin normally are,
        // and an up and a down arrow on each of the four cards of the alarm time.
        _done = new HeaderButton("DONE", 50, primary: true);
        _cancel = new HeaderButton("CANCEL", 62, primary: false);
        if (!compact) // the compact clock switches to the full form for setting the alarm
        {
            DoneRect = new Rect(M + hw - Pad - _done.Width, headMid - HeaderButton.H / 2, _done.Width, HeaderButton.H);
            CancelRect = new Rect(DoneRect.X - 8 - _cancel.Width, DoneRect.Y, _cancel.Width, HeaderButton.H);
            Place(_done, DoneRect.X, DoneRect.Y);
            Place(_cancel, CancelRect.X, CancelRect.Y);
            for (int i = 0; i < 4 && i < _digitRects.Count; i++)
            {
                var r = _digitRects[i];
                Place(new SetArrow(up: true), r.X + r.Width / 2 - 7, r.Y + 8);
                Place(new SetArrow(up: false), r.X + r.Width / 2 - 7, r.Bottom - 16);
            }

            Children.Add(_grip);
            SetLeft(_grip, M + hw - Grip.Box - 5.5);
            SetTop(_grip, M + hh - Grip.Box - 5.5);

            if (ShowWeather)
            {
                double footerTop = M + HeadH + Look.ModH + 12;
                double leftX = M + Pad + 2;
                double rightEdge = M + hw - Pad - 12;

                _weatherCityText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 13.5 * _weatherTextScale,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _weatherTextBrush ?? theme.Date,
                    IsHitTestVisible = false,
                };
                _weatherCondText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 11.5 * _weatherTextScale,
                    Foreground = _weatherTextBrush ?? theme.Weekday,
                    IsHitTestVisible = false,
                };
                Children.Add(_weatherCityText);
                Children.Add(_weatherCondText);
                SetLeft(_weatherCityText, leftX);
                SetTop(_weatherCityText, footerTop + 2);
                SetLeft(_weatherCondText, leftX);
                SetTop(_weatherCondText, footerTop + 20);

                _weatherIcon = new WeatherIcon();
                _weatherTempText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 24 * _weatherTextScale,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _weatherTextBrush ?? theme.Date,
                    IsHitTestVisible = false,
                };
                _weatherRangeText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 11.5 * _weatherTextScale,
                    Foreground = _weatherTextBrush ?? theme.Weekday,
                    IsHitTestVisible = false,
                };

                var rightPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                rightPanel.Children.Add(_weatherIcon);
                var tempStack = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                tempStack.Children.Add(_weatherTempText);
                tempStack.Children.Add(_weatherRangeText);
                rightPanel.Children.Add(tempStack);

                Children.Add(rightPanel);
                SetRight(rightPanel, DesignW - rightEdge);
                SetTop(rightPanel, footerTop);

                ApplyWeatherVisuals();
            }

            if (ShowSecondaryClock)
            {
                double leftX = M + Pad + 2;
                double rightEdge = M + hw - Pad - 12;
                double secTop = ShowWeather ? (M + HeadH + Look.ModH + 62) : (M + HeadH + Look.ModH + 14);

                if (ShowWeather)
                {
                    var divider = new Border
                    {
                        Width = Math.Max(40, rightEdge - leftX),
                        Height = 1,
                        Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                        IsHitTestVisible = false,
                    };
                    Children.Add(divider);
                    SetLeft(divider, leftX);
                    SetTop(divider, secTop - 6);
                }

                var leftSec = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                _secondaryLabelText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 12 * _weatherTextScale,
                    FontWeight = FontWeights.Bold,
                    Foreground = _weatherTextBrush ?? theme.Weekday,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                _secondaryTimeText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 14.5 * _weatherTextScale,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _weatherTextBrush ?? theme.Date,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                leftSec.Children.Add(_secondaryLabelText);
                leftSec.Children.Add(_secondaryTimeText);
                Children.Add(leftSec);
                SetLeft(leftSec, leftX);
                SetTop(leftSec, secTop);

                var rightSec = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                _secondaryWeatherIcon = new WeatherIcon
                {
                    LayoutTransform = new ScaleTransform(0.68, 0.68),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                _secondaryWeatherText = new TextBlock
                {
                    FontFamily = Look.LabelFace.FontFamily,
                    FontSize = 12.5 * _weatherTextScale,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _weatherTextBrush ?? theme.Date,
                    Margin = new Thickness(5, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                };
                rightSec.Children.Add(_secondaryWeatherIcon);
                rightSec.Children.Add(_secondaryWeatherText);
                Children.Add(rightSec);
                SetRight(rightSec, DesignW - rightEdge);
                SetTop(rightSec, secTop - 3);

                ApplySecondaryClockVisuals();
                ApplySecondaryWeatherVisuals();
            }
            SetTop(_grip, M + hh - Grip.Box - 5.5);
        }

        void Place(FrameworkElement el, double left, double top)
        {
            el.Visibility = Visibility.Hidden;
            _setOnly.Add(el);
            Children.Add(el);
            SetLeft(el, left);
            SetTop(el, top);
        }
    }

    private static readonly Dictionary<string, ImageSource> ShadowCache = new();

    /// <summary>
    /// The soft shadow is painted once into a picture and then only stretched.
    /// A live blur would be recalculated on every flip and every step of a resize.
    /// </summary>
    private ImageSource ShadowImage()
    {
        string key = $"{Seconds}/{Compact}/{Hour12}/{ShowWeather}/{ShowSecondaryClock}";
        if (ShadowCache.TryGetValue(key, out var cached)) return cached;

        var c = new Canvas { Width = DesignW, Height = DesignH };
        if (Compact)
        {
            // a small clock gets a small, tight shadow
            c.Children.Add(Shadow(blur: 11, depth: 0, opacity: 0.28));
            c.Children.Add(Shadow(blur: 7, depth: 3, opacity: 0.42));
        }
        else
        {
            c.Children.Add(Shadow(blur: 30, depth: 0, opacity: 0.30));
            c.Children.Add(Shadow(blur: 16, depth: 8, opacity: 0.46));
        }
        var size = new Size(DesignW, DesignH);
        c.Measure(size);
        c.Arrange(new Rect(size));
        c.UpdateLayout();

        const double k = 1.5;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(DesignW * k), (int)Math.Ceiling(DesignH * k),
            96 * k, 96 * k, PixelFormats.Pbgra32);
        bmp.Render(c);
        bmp.Freeze();
        ShadowCache[key] = bmp;
        return bmp;
    }

    private FrameworkElement Shadow(double blur, double depth, double opacity)
    {
        var r = new System.Windows.Shapes.Rectangle
        {
            Width = Housing.Width - 6,
            Height = Housing.Height - 6,
            RadiusX = Compact ? 9 : 14,
            RadiusY = Compact ? 9 : 14,
            Fill = Brushes.Black,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270, Opacity = opacity, Color = Colors.Black },
        };
        SetLeft(r, Housing.X + 3);
        SetTop(r, Housing.Y + 3);
        return r;
    }

    private void PlaceDate() => SetLeft(_date, M + Pad + 1 + _weekday.TextWidth + 13);

    private void PlaceAlarmLabel()
    {
        if (Compact) return; // the compact clock has no header line, so there is nothing to place
        _alarmLabel.Text = _alarmOn && !_setMode ? _alarmText : "";
        SetLeft(_alarmLabel, BellRect.X - 2 - _alarmLabel.TextWidth);
    }

    private void SetHeader(DateTime now)
    {
        if (_setMode)
        {
            _weekday.Text = "SET ALARM";
            _date.Text = "";
        }
        else
        {
            var (primary, secondary) = FormatHeaderDate(now, DisplayCulture, DateFormat);
            _weekday.Text = primary;
            _date.Text = secondary;
        }
        PlaceDate();
    }

    // ---------- alarm ----------

    public Rect BellRect { get; private set; }

    /// <summary>Where digit number <paramref name="i"/> sits (0 and 1 are the hours, 2 and 3 the minutes).</summary>
    public Rect DigitRect(int i) => i >= 0 && i < _digitRects.Count ? _digitRects[i] : Rect.Empty;

    /// <summary>A time in words: "07:05" on the 24-hour clock, "7:05 AM" on the 12-hour clock.</summary>
    public static string TimeText(int hour, int minute, bool hour12) =>
        hour12 ? $"{(hour + 11) % 12 + 1}:{minute:00} {(hour < 12 ? "AM" : "PM")}" : $"{hour:00}:{minute:00}";

    /// <summary>
    /// What the cards show for a time, one character per digit card. On the 12-hour clock the hours run
    /// from 1 to 12 and a single-digit hour leaves the first card blank.
    /// </summary>
    private string Cards(int hour, int minute, int second)
    {
        string h = Hour12 ? ((hour + 11) % 12 + 1).ToString(CultureInfo.InvariantCulture).PadLeft(2) : $"{hour:00}";
        return Seconds ? $"{h}{minute:00}{second:00}" : $"{h}{minute:00}";
    }

    private static char Half(int hour) => hour < 12 ? 'A' : 'P';

    /// <summary>Show whether the alarm is set, and for what time (shown next to the bell).</summary>
    public void SetAlarm(bool on, int hour, int minute)
    {
        _alarmOn = on;
        _alarmText = TimeText(hour, minute, Hour12);
        _bell.Armed = on;
        _bell.ToolTip = on ? $"Alarm at {_alarmText}. Click to switch it off." : "Alarm off. Click to set it.";
        PlaceAlarmLabel();
    }

    public Rect DoneRect { get; private set; }
    public Rect CancelRect { get; private set; }

    public void SetBellHover(bool over) => _bell.Hover = over;

    public void SetSetButtonsHover(bool done, bool cancel)
    {
        _done.Hover = done;
        _cancel.Hover = cancel;
    }

    /// <summary>
    /// The alarm rings: digits, dots and bell turn red for the flash (<paramref name="red"/> true)
    /// and back to normal between flashes.
    /// </summary>
    public void SetAlarmFlash(bool red)
    {
        if (Look.AlarmFlash == red) return;
        Look.AlarmFlash = red;
        RepaintInk();
        _bell.InvalidateVisual();
    }

    /// <summary>Paint the whole clock again (a colour changed).</summary>
    public void Repaint()
    {
        RepaintFrame();
        RepaintInk();
    }

    public void SetWeather(WeatherSnapshot? snapshot, bool useFahrenheit)
    {
        _lastWeather = snapshot;
        _lastFahrenheit = useFahrenheit;
        ApplyWeatherVisuals();
    }

    public void SetSecondaryClock(string label, DateTime secondaryNow)
    {
        _lastSecondaryLabel = string.IsNullOrWhiteSpace(label) ? "UTC" : label.Trim().ToUpperInvariant();
        _lastSecondaryTime = secondaryNow;
        ApplySecondaryClockVisuals();
    }

    public void SetSecondaryWeather(WeatherSnapshot? snapshot, bool showSecondaryWeather, bool useFahrenheit)
    {
        _lastSecondaryWeather = snapshot;
        _showSecondaryWeather = showSecondaryWeather;
        _lastFahrenheit = useFahrenheit;
        ApplySecondaryWeatherVisuals();
    }

    private void ApplySecondaryClockVisuals()
    {
        if (_secondaryLabelText == null || _secondaryTimeText == null)
            return;

        _secondaryLabelText.Text = _lastSecondaryLabel;
        _secondaryTimeText.Text = TimeText(_lastSecondaryTime.Hour, _lastSecondaryTime.Minute, Hour12);
    }

    private void ApplySecondaryWeatherVisuals()
    {
        if (_secondaryWeatherIcon == null || _secondaryWeatherText == null)
            return;

        if (!_showSecondaryWeather)
        {
            _secondaryWeatherIcon.Visibility = Visibility.Collapsed;
            _secondaryWeatherText.Visibility = Visibility.Collapsed;
            return;
        }

        _secondaryWeatherText.Visibility = Visibility.Visible;
        if (_lastSecondaryWeather is { } sw)
        {
            _secondaryWeatherIcon.Kind = WeatherService.MapWmoCode(sw.WeatherCode, sw.IsDay);
            _secondaryWeatherIcon.Visibility = Visibility.Visible;
            _secondaryWeatherText.Text = $"{sw.City} {sw.FormatCurrent(_lastFahrenheit)}";
        }
        else
        {
            _secondaryWeatherIcon.Visibility = Visibility.Collapsed;
            _secondaryWeatherText.Text = $"{App.SecondaryWeatherService.City} --°";
        }
    }

    private void ApplyWeatherVisuals()
    {
        if (_weatherCityText == null || _weatherCondText == null || _weatherTempText == null || _weatherRangeText == null || _weatherIcon == null)
            return;

        if (_lastWeather is { } w)
        {
            _weatherCityText.Text = w.City;
            _weatherCondText.Text = WeatherService.DescribeWmoCode(w.WeatherCode, DisplayCulture);
            _weatherTempText.Text = w.FormatCurrent(_lastFahrenheit);
            _weatherRangeText.Text = w.FormatRange(_lastFahrenheit);
            _weatherIcon.Kind = WeatherService.MapWmoCode(w.WeatherCode, w.IsDay);
            _weatherIcon.Visibility = Visibility.Visible;
        }
        else
        {
            _weatherCityText.Text = App.WeatherService.City;
            bool english = DisplayCulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);
            _weatherCondText.Text = english ? "Loading weather..." : "Cargando clima...";
            _weatherTempText.Text = "--°";
            _weatherRangeText.Text = "";
            _weatherIcon.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Paint the frame and everything written on it again (its colour changed).</summary>
    private void RepaintFrame()
    {
        var t = Look.T;
        _housing.InvalidateVisual();
        _weekday.Brush = _dateTextBrush ?? t.Weekday;
        _date.Brush = _dateTextBrush ?? t.Date;
        _alarmLabel.Brush = _alarmTextBrush ?? t.Weekday;
        if (_weatherCityText != null) _weatherCityText.Foreground = _weatherTextBrush ?? t.Date;
        if (_weatherCondText != null) _weatherCondText.Foreground = _weatherTextBrush ?? t.Weekday;
        if (_weatherTempText != null) _weatherTempText.Foreground = _weatherTextBrush ?? t.Date;
        if (_weatherRangeText != null) _weatherRangeText.Foreground = _weatherTextBrush ?? t.Weekday;
        if (_secondaryLabelText != null) _secondaryLabelText.Foreground = _weatherTextBrush ?? t.Weekday;
        if (_secondaryTimeText != null) _secondaryTimeText.Foreground = _weatherTextBrush ?? t.Date;
        if (_secondaryWeatherText != null) _secondaryWeatherText.Foreground = _weatherTextBrush ?? t.Date;
        _pin.InvalidateVisual();
        _bell.InvalidateVisual();
        _grip.InvalidateVisual();
        foreach (var el in _setOnly) el.InvalidateVisual();
    }

    /// <summary>Paint the cards with their digits, dots and AM/PM letters again (a colour changed).</summary>
    public void RepaintInk()
    {
        foreach (var d in _digits) d.Repaint();
        foreach (var c in _colons) c.Repaint();
        _meridiem?.Repaint();
    }

    /// <summary>
    /// Switch between showing the time and showing the alarm time for setting.
    /// While setting, Done and Cancel take the place of bell and pin, and the cards get arrows.
    /// </summary>
    public void SetSetMode(bool on)
    {
        _setMode = on;
        SetHeader(DateTime.Now);
        PlaceAlarmLabel();
        var normal = on ? Visibility.Hidden : Visibility.Visible;
        _bell.Visibility = normal;
        _pin.Visibility = normal;
        foreach (var el in _setOnly) el.Visibility = on ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>
    /// While setting: put the alarm time on the cards. Going up, the cards turn like on the real thing;
    /// going down they change at once, because a flap display can only turn forward.
    /// </summary>
    public void ShowAlarmDigits(int hour, int minute, bool turn)
    {
        _started = true;
        string t = Cards(hour, minute, 0);
        for (int i = 0; i < _digits.Count; i++)
        {
            char c = i < 4 ? t[i] : ' ';
            if (turn && i < 4) _digits[i].SetTarget(c); else _digits[i].SetInstant(c);
        }
        if (turn) _meridiem?.SetTarget(Half(hour)); else _meridiem?.SetInstant(Half(hour));
    }

    /// <summary>Show a time. The first call after a build runs the board-style start-up shuffle.</summary>
    public void SetTime(DateTime now)
    {
        _lastTime = now;
        SetHeader(now);
        string t = Cards(now.Hour, now.Minute, now.Second);
        char half = Half(now.Hour);

        if (_started)
        {
            for (int i = 0; i < _digits.Count; i++) _digits[i].SetTarget(t[i]);
            _meridiem?.SetTarget(half);
            return;
        }

        _started = true;
        for (int i = 0; i < _digits.Count; i++)
        {
            var module = _digits[i];
            char c = t[i];
            var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120 + i * 95) };
            delay.Tick += (_, _) => { delay.Stop(); module.SetTarget(c); };
            delay.Start();
        }
        if (_meridiem is { } card)
        {
            var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120 + _digits.Count * 95) };
            delay.Tick += (_, _) => { delay.Stop(); card.SetTarget(half); };
            delay.Start();
        }
    }

    /// <summary>Show a time at once, no motion (used after switching the seconds on or off, and for test pictures).</summary>
    public void SetTimeInstant(DateTime now)
    {
        _lastTime = now;
        SetHeader(now);
        _started = true;
        string t = Cards(now.Hour, now.Minute, now.Second);
        for (int i = 0; i < _digits.Count; i++) _digits[i].SetInstant(t[i]);
        _meridiem?.SetInstant(Half(now.Hour));
    }

    public void DebugPose(int index, char from, char to, double angle)
    {
        if (index >= 0 && index < _digits.Count) _digits[index].DebugPose(from, to, angle);
    }

    public void DebugInstant(int index, char c)
    {
        if (index >= 0 && index < _digits.Count) _digits[index].SetInstant(c);
    }

    public int DigitCount => _digits.Count;

    public void SetHover(bool over, bool animate = true)
    {
        if (!animate)
        {
            _grip.BeginAnimation(OpacityProperty, null);
            _grip.Opacity = over ? 1 : 0;
            return;
        }
        _grip.BeginAnimation(OpacityProperty,
            new DoubleAnimation(over ? 1 : 0, TimeSpan.FromMilliseconds(over ? 160 : 260)));
    }

    public void SetPinHover(bool over) => _pin.Hover = over;
}
