using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Win32;

namespace FlipClock;

/// <summary>
/// The widget window: no frame, see-through around the housing.
/// Drag the clock to move it, drag an edge or corner to scale it, click the pin for always on top.
/// </summary>
internal sealed class ClockWindow : Window
{
    private const double MinScale = 0.2, MaxScale = 5;

    // Below this size the date line, bell and pin are too small to read: the clock becomes "compact"
    // (cards only). It turns back into the full clock when it is made clearly bigger again.
    private const double CompactBelow = 0.34, FullAbove = 0.42;
    private (double scale, double left, double top)? _compactReturn;
    private readonly DispatcherTimer _guardTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
    private bool _hiddenForFullScreen;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "FlipClock";
    private const int HotkeyIdToggleVisible = 1001;
    private const int HotkeyIdToggleClickThrough = 1002;
    private const int HotkeyIdOpenSettings = 1003;

    private readonly Settings _s;
    private readonly ClockFace _face;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly DispatcherTimer _warmTimer = new(DispatcherPriority.Background);
    private readonly DispatcherTimer _hourOff = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly DispatcherTimer _peekTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
    private string _soundMode = "flip"; // "off", "flip" = every card, "hour" = only at the full hour
    private MenuItem _miSoundFlip = null!, _miSoundHour = null!, _miSoundOff = null!;
    private readonly DispatcherTimer _alarmWarmTimer = new(DispatcherPriority.Background);
    private readonly DispatcherTimer _ringTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _setIdle = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _flashOff = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int _prevHour, _prevMinute;
    private MenuItem _miTaskbar = null!;
    private MenuItem _miTop = null!, _miSeconds = null!, _miAutostart = null!, _miBlack = null!, _miWhite = null!, _miAlarm = null!;
    private MenuItem _miHour12 = null!, _miUseNtp = null!, _miClickThrough = null!, _miWeather = null!;
    private TimeZoneInfo _timeZone = TimeZoneInfo.Local;
    private TimeZoneInfo _secondaryTimeZone = TimeZoneInfo.Utc;
    private TaskbarIcon? _trayIcon;
    private Theme _look = Theme.Black; // black or white; Look.T is this look, perhaps with another frame colour
    private ColorWindow? _colorWindow;
    private SettingsWindow? _settingsWindow;
    private bool _setting, _ringing, _peeking, _snapped;
    private int _ringLeft;
    private string _lastRung = "";

    private IntPtr _hwnd;
    private double _scale;
    private bool _resizing, _fixingTop;
    private int _dirX, _dirY;
    private Native.POINT _startCursor;
    private Native.RECT _startRect;

    public ClockWindow(Settings settings)
    {
        _s = settings;
        _scale = Math.Clamp(_s.Scale, MinScale, MaxScale);

        Title = "AuDesktopClock";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = _s.Topmost;
        Opacity = Math.Clamp(_s.ClockOpacity, 0.25, 1.0);

        _timeZone = ResolveTimeZone(_s.TimeZoneId);
        _secondaryTimeZone = ResolveTimeZone(_s.SecondaryTimeZoneId);
        _onNtpStateChanged = (_, _) => Dispatcher.BeginInvoke(Tick);
        App.NtpTimeService.StateChanged += _onNtpStateChanged;
        App.NtpTimeService.Configure(_s.UseNtpTime, _s.NtpServer);
        _onWeatherUpdated = (_, _) => Dispatcher.BeginInvoke(ApplyWeather);
        App.WeatherService.WeatherUpdated += _onWeatherUpdated;
        App.WeatherService.Configure(_s.ShowWeather, _s.WeatherCity, _s.WeatherLatitude, _s.WeatherLongitude);
        _onSecondaryWeatherUpdated = (_, _) => Dispatcher.BeginInvoke(ApplySecondaryWeather);
        App.SecondaryWeatherService.WeatherUpdated += _onSecondaryWeatherUpdated;
        App.SecondaryWeatherService.Configure(_s.ShowSecondaryClock && _s.ShowSecondaryWeather, _s.SecondaryWeatherCity, _s.SecondaryWeatherLatitude, _s.SecondaryWeatherLongitude);

        _look = _s.Style == "white" ? Theme.White : Theme.Black;
        ApplyColors();
        _soundMode = _s.SoundMode is "off" or "hour" ? _s.SoundMode : "flip";
        ApplySoundMode();
        _face = new ClockFace(_s.Seconds, _s.Compact, _s.Hour12, _s.ShowWeather, _s.ShowSecondaryClock) { Pinned = _s.Topmost };
        _face.SetTextStyles(_s.DateTextScale, _s.DateTextColor, _s.AlarmTextScale, _s.AlarmTextColor, _s.WeatherTextScale, _s.WeatherTextColor);
        _face.SetDisplayCultureAndDateFormat(ClockFace.ResolveCulture(_s.CultureName), _s.DateFormat);
        ApplyWeather();
        ApplySecondaryWeather();
        _face.SetSecondaryClock(_s.SecondaryClockLabel, CurrentSecondaryClockTime());
        _guardTimer.Tick += (_, _) => GuardTopmost();
        if (_s.Topmost) _guardTimer.Start();
        _peekTimer.Tick += (_, _) => CheckPeek();
        _face.SetAlarm(_s.AlarmOn, _s.AlarmHour, _s.AlarmMinute);
        Content = new Viewbox { Child = _face, Stretch = Stretch.Uniform };

        _alarmWarmTimer.Tick += (_, _) =>
        {
            _alarmWarmTimer.Stop();
            AlarmSound.Warm();
        };
        _ringTimer.Tick += (_, _) => RingTick();
        _flashOff.Tick += (_, _) =>
        {
            _flashOff.Stop();
            _face.SetAlarmFlash(false);
        };
        _setIdle.Tick += (_, _) => CancelSet(); // nothing touched for 30 s: back to the clock, nothing changed

        ApplyScale();
        PlaceOnScreen();
        KeepAutostartCurrent();
        ContextMenu = BuildMenu();
        ConfigureTrayIcon();

        _warmTimer.Tick += (_, _) =>
        {
            _warmTimer.Stop();
            FlapSound.WarmAlways();
        };
        _hourOff.Tick += (_, _) =>
        {
            _hourOff.Stop();
            if (_soundMode == "hour") FlapSound.Enabled = false; // clacks already ordered still play
        };
        Loaded += (_, _) =>
        {
            TrimSoon(4000);
            if (!FlapSound.Enabled)
            {
                Tick();
                return;
            }
            // With sound: hold the start-up shuffle until the sound stream runs (at most 2 s),
            // so the first cards are heard and not swallowed.
            FlapSound.Warm();
            int waited = 0;
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            wait.Tick += (_, _) =>
            {
                waited += 30;
                if (!FlapSound.IsOpen && waited < 2000) return;
                wait.Stop();
                Tick();
            };
            wait.Start();
        };
        _timer.Tick += (_, _) => Tick();
        Closing += (_, _) =>
        {
            SaveState();
            // Somebody closes the window (Alt+F4, or Windows asking politely): that ends the clock.
            // Only when the clock itself opens its window afresh, or when Windows removes the window
            // without asking (then this is never reached), does App open a new one.
            if (!_reopening) App.Quitting = true;
        };
        _onDisplay = (_, _) => Dispatcher.BeginInvoke(KeepVisible);
        // after standby, or when Windows corrects the time, show the right time at once
        _onTime = (_, _) => Dispatcher.BeginInvoke(Tick);
        _onPower = (_, e) =>
        {
            if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(Tick);
        };
        SystemEvents.DisplaySettingsChanged += _onDisplay;
        SystemEvents.TimeChanged += _onTime;
        SystemEvents.PowerModeChanged += _onPower;
    }

    private readonly EventHandler _onDisplay, _onTime, _onNtpStateChanged, _onWeatherUpdated, _onSecondaryWeatherUpdated;
    private readonly PowerModeChangedEventHandler _onPower;
    private bool _closed, _reopening, _wasAnchored;

    /// <summary>
    /// The window is gone (the clock is closing, or it is being opened afresh, see UpdateTaskbarAnchor):
    /// stop everything that would otherwise keep ticking for a window that no longer exists.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _hwnd = IntPtr.Zero;
        foreach (var t in new[] { _timer, _guardTimer, _warmTimer, _alarmWarmTimer, _ringTimer, _flashOff, _setIdle, _hourOff, _peekTimer })
            t.Stop();
        _taskbarWatch?.Stop();
        UnregisterHotkeys();
        App.NtpTimeService.StateChanged -= _onNtpStateChanged;
        App.WeatherService.WeatherUpdated -= _onWeatherUpdated;
        App.SecondaryWeatherService.WeatherUpdated -= _onSecondaryWeatherUpdated;
        SystemEvents.DisplaySettingsChanged -= _onDisplay;
        SystemEvents.TimeChanged -= _onTime;
        SystemEvents.PowerModeChanged -= _onPower;
        _trayIcon?.Dispose();
        _settingsWindow?.Close();
        base.OnClosed(e);
    }

    private void ApplyWeather()
    {
        if (!_closed)
            _face.SetWeather(App.WeatherService.Current, _s.WeatherFahrenheit);
    }

    private void ApplySecondaryWeather()
    {
        if (!_closed)
            _face.SetSecondaryWeather(App.SecondaryWeatherService.Current, _s.ShowSecondaryWeather, _s.WeatherFahrenheit);
    }

    internal Settings CurrentSettings => _s;
    internal double CurrentScale => _scale;
    internal bool IsCompact => _face.Compact;
    internal bool IsOnTaskbar => OnTaskbar;
    internal bool IsWhiteStyle => _look == Theme.White;
    internal bool IsAutostartEnabled => AutostartOn();

    internal void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        var w = new SettingsWindow(this);
        _settingsWindow = w;
        w.Closed += (_, _) => _settingsWindow = null;
        w.Show();
        w.Activate();
    }

    internal void SetTimeZone(string? timeZoneId)
    {
        _s.TimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? null : timeZoneId;
        _timeZone = ResolveTimeZone(_s.TimeZoneId);
        _face.SetTimeInstant(CurrentClockTime());
        SaveState();
        Tick();
    }

    internal void SetNtp(bool useNtp, string? server)
    {
        _s.UseNtpTime = useNtp;
        _s.NtpServer = string.IsNullOrWhiteSpace(server) ? NtpTimeService.DefaultServer : server.Trim();
        App.NtpTimeService.Configure(_s.UseNtpTime, _s.NtpServer);
        SaveState();
    }

    internal void SetScale(double scale)
    {
        _scale = Math.Clamp(scale, MinScale, MaxScale);
        ApplyScale();
        KeepVisible();
        SaveStateSoon();
    }

    internal void SetCompact(bool compact)
    {
        if (_setting || _face.Compact == compact) return;
        SwitchLayout(compact);
        KeepVisible();
        SaveState();
    }

    internal void SetAlarmTime(int hour, int minute)
    {
        _s.AlarmHour = Math.Clamp(hour, 0, 23);
        _s.AlarmMinute = Math.Clamp(minute, 0, 59);
        _face.SetAlarm(_s.AlarmOn, _s.AlarmHour, _s.AlarmMinute);
        SaveState();
        Tick();
    }

    internal void SetWeatherConfig(string city, bool useFahrenheit)
    {
        var normalized = string.IsNullOrWhiteSpace(city) ? "Madrid" : city.Trim();
        if (!string.Equals(_s.WeatherCity, normalized, StringComparison.OrdinalIgnoreCase))
        {
            _s.WeatherLatitude = null;
            _s.WeatherLongitude = null;
            _s.WeatherRegion = null;
        }
        _s.WeatherCity = normalized;
        _s.WeatherFahrenheit = useFahrenheit;
        if (_s.ShowWeather)
            App.WeatherService.Configure(true, _s.WeatherCity, _s.WeatherLatitude, _s.WeatherLongitude);
        ApplyWeather();
        ApplySecondaryWeather();
        SaveState();
    }

    internal void SetWeatherLocation(WeatherLocation location, bool useFahrenheit)
    {
        _s.WeatherCity = location.Name;
        _s.WeatherRegion = location.DisplayLabel;
        _s.WeatherLatitude = location.Latitude;
        _s.WeatherLongitude = location.Longitude;
        _s.WeatherFahrenheit = useFahrenheit;

        _s.RecentWeatherLocations.RemoveAll(l =>
            string.Equals(l.DisplayLabel, location.DisplayLabel, StringComparison.OrdinalIgnoreCase));
        _s.RecentWeatherLocations.Insert(0, location);
        if (_s.RecentWeatherLocations.Count > Settings.RecentWeatherLocationsKept)
        {
            _s.RecentWeatherLocations.RemoveRange(Settings.RecentWeatherLocationsKept,
                _s.RecentWeatherLocations.Count - Settings.RecentWeatherLocationsKept);
        }

        if (_s.ShowWeather)
            App.WeatherService.Configure(true, _s.WeatherCity, _s.WeatherLatitude, _s.WeatherLongitude);
        ApplyWeather();
        ApplySecondaryWeather();
        SaveState();
    }

    internal void SetTextStyles(
        double dateScale,
        string? dateColor,
        double alarmScale,
        string? alarmColor,
        double weatherScale,
        string? weatherColor)
    {
        _s.DateTextScale = Math.Clamp(dateScale, 0.75, 1.4);
        _s.DateTextColor = Hsv.TryHex(dateColor, out var dc) ? Hsv.Hex(dc) : null;
        _s.AlarmTextScale = Math.Clamp(alarmScale, 0.75, 1.4);
        _s.AlarmTextColor = Hsv.TryHex(alarmColor, out var ac) ? Hsv.Hex(ac) : null;
        _s.WeatherTextScale = Math.Clamp(weatherScale, 0.75, 1.4);
        _s.WeatherTextColor = Hsv.TryHex(weatherColor, out var wc) ? Hsv.Hex(wc) : null;

        _face.SetTextStyles(_s.DateTextScale, _s.DateTextColor, _s.AlarmTextScale, _s.AlarmTextColor, _s.WeatherTextScale, _s.WeatherTextColor);
        _face.Pinned = Topmost;
        RestoreAlarmDisplay();
        _face.SetTimeInstant(CurrentClockTime());
        _face.SetSecondaryClock(_s.SecondaryClockLabel, CurrentSecondaryClockTime());
        ApplyWeather();
        ApplySecondaryWeather();
        SaveStateSoon();
    }

    internal void ResetTextStyles() => SetTextStyles(1.0, null, 1.0, null, 1.0, null);

    internal void SetSecondaryClock(bool show, string label, string? timeZoneId)
    {
        bool visibilityChanged = _s.ShowSecondaryClock != show;
        _s.ShowSecondaryClock = show;
        _s.SecondaryClockLabel = string.IsNullOrWhiteSpace(label) ? "UTC" : label.Trim();
        _s.SecondaryTimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? null : timeZoneId;
        _secondaryTimeZone = ResolveTimeZone(_s.SecondaryTimeZoneId);

        if (visibilityChanged)
        {
            _face.Build(_face.Seconds, _face.Compact, _face.Hour12, _face.ShowWeather, show);
            _face.Pinned = Topmost;
            RestoreAlarmDisplay();
            _face.SetTimeInstant(CurrentClockTime());
            ApplyScale();
            FitOnScreen();
            KeepVisible();
            ApplyWeather();
        }

        _face.SetSecondaryClock(_s.SecondaryClockLabel, CurrentSecondaryClockTime());
        App.SecondaryWeatherService.Configure(_s.ShowSecondaryClock && _s.ShowSecondaryWeather,
            _s.SecondaryWeatherCity, _s.SecondaryWeatherLatitude, _s.SecondaryWeatherLongitude);
        ApplySecondaryWeather();
        SaveState();
    }

    internal void SetSecondaryWeatherEnabled(bool show)
    {
        _s.ShowSecondaryWeather = show;
        App.SecondaryWeatherService.Configure(_s.ShowSecondaryClock && show,
            _s.SecondaryWeatherCity, _s.SecondaryWeatherLatitude, _s.SecondaryWeatherLongitude);
        ApplySecondaryWeather();
        SaveState();
    }

    internal void SetSecondaryWeatherLocation(WeatherLocation location)
    {
        _s.SecondaryWeatherCity = location.Name;
        _s.SecondaryWeatherRegion = location.DisplayLabel;
        _s.SecondaryWeatherLatitude = location.Latitude;
        _s.SecondaryWeatherLongitude = location.Longitude;
        App.SecondaryWeatherService.Configure(_s.ShowSecondaryClock && _s.ShowSecondaryWeather,
            _s.SecondaryWeatherCity, _s.SecondaryWeatherLatitude, _s.SecondaryWeatherLongitude);
        ApplySecondaryWeather();
        SaveState();
    }

    internal void SetClockOpacity(double opacity)
    {
        _s.ClockOpacity = Math.Clamp(opacity, 0.25, 1.0);
        if (!_hiddenForFullScreen && !_peeking)
            Opacity = _s.ClockOpacity;
        SaveStateSoon();
    }

    internal string HotkeyStatusMessage { get; private set; } = "";
    internal bool CanRestorePreviousPosition => _s.LastFreeLeft.HasValue && _s.LastFreeTop.HasValue;

    internal void SetGlobalHotkeys(bool enabled, string toggleVisible, string toggleClickThrough, string openSettings)
    {
        _s.GlobalHotkeysEnabled = enabled;
        _s.HotkeyToggleVisible = GlobalHotkeys.Normalize(toggleVisible, GlobalHotkeys.DefaultToggleVisible);
        _s.HotkeyToggleClickThrough = GlobalHotkeys.Normalize(toggleClickThrough, GlobalHotkeys.DefaultToggleClickThrough);
        _s.HotkeyOpenSettings = GlobalHotkeys.Normalize(openSettings, GlobalHotkeys.DefaultOpenSettings);
        RegisterHotkeys();
        SaveState();
    }

    internal void SetHoverPeek(bool enabled, double peekOpacity)
    {
        _s.HoverPeekEnabled = enabled;
        _s.HoverPeekOpacity = Math.Clamp(peekOpacity, 0.10, 0.60);
        if (!enabled)
            EndPeek();
        else if (_peeking)
            Opacity = _s.HoverPeekOpacity;
        SaveStateSoon();
    }

    internal void SnapToPosition(SnapPosition position)
    {
        if (!_snapped)
        {
            _s.LastFreeLeft = Left;
            _s.LastFreeTop = Top;
        }

        var work = CurrentMonitorWorkArea();
        var (left, top) = ClockSnapHelper.ComputeSnapPoint(position, work, Width, Height, 12);
        Left = left;
        Top = top;
        _snapped = true;
        KeepVisible();
        SaveState();
        UpdateTaskbarAnchor();
    }

    internal void RestorePreviousPosition()
    {
        if (_s.LastFreeLeft is not double l || _s.LastFreeTop is not double t)
            return;

        Left = l;
        Top = t;
        _snapped = false;
        _s.LastFreeLeft = null;
        _s.LastFreeTop = null;
        KeepVisible();
        SaveState();
        UpdateTaskbarAnchor();
    }

    private Rect CurrentMonitorWorkArea()
    {
        var work = SystemParameters.WorkArea;
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (_hwnd != IntPtr.Zero && Native.GetWindowRect(_hwnd, out var r)
            && Native.GetMonitorInfo(Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST), ref info))
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            work = new Rect(
                info.rcWork.Left / dpi,
                info.rcWork.Top / dpi,
                (info.rcWork.Right - info.rcWork.Left) / dpi,
                (info.rcWork.Bottom - info.rcWork.Top) / dpi);
        }
        return work;
    }

    internal void SetCultureAndDateFormat(string? cultureName, string? dateFormat)
    {
        _s.CultureName = string.IsNullOrWhiteSpace(cultureName) ? null : cultureName.Trim();
        _s.DateFormat = string.IsNullOrWhiteSpace(dateFormat) ? null : dateFormat.Trim();
        _face.SetDisplayCultureAndDateFormat(ClockFace.ResolveCulture(_s.CultureName), _s.DateFormat);
        SaveState();
    }

    internal void SetClickThrough(bool on)
    {
        _s.ClickThrough = on;
        if (on) EndPeek();
        ApplyClickThrough();
        SaveState();
    }

    internal void SetTaskbarPinned(bool on)
    {
        if (on && !OnTaskbar) PutOnTaskbar();
        else if (!on && OnTaskbar) TakeOffTaskbar();
    }

    internal void SetAutostartEnabled(bool on)
    {
        SetAutostart(on);
        _miAutostart.IsChecked = AutostartOn();
    }

    internal void SetShowWeather(bool on)
    {
        _s.ShowWeather = on;
        _face.Build(_face.Seconds, _face.Compact, _face.Hour12, on);
        _face.Pinned = Topmost;
        RestoreAlarmDisplay();
        _face.SetTimeInstant(CurrentClockTime());
        ApplyScale();
        FitOnScreen();
        KeepVisible();
        App.WeatherService.Configure(on, _s.WeatherCity, _s.WeatherLatitude, _s.WeatherLongitude);
        ApplyWeather();
        SaveState();
    }

    private void OpenWeatherSettings()
    {
        var dialog = new WeatherWindow(_s.WeatherCity, _s.WeatherFahrenheit) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        _s.WeatherCity = dialog.SelectedCity;
        _s.WeatherFahrenheit = dialog.UseFahrenheit;
        if (!_s.ShowWeather)
        {
            SetShowWeather(true);
        }
        else
        {
            App.WeatherService.Configure(true, _s.WeatherCity);
            ApplyWeather();
            SaveState();
        }
    }

    private DateTime CurrentClockTime() =>
        TimeZoneInfo.ConvertTime(App.NtpTimeService.GetCurrentTime(), _timeZone).DateTime;

    private DateTime CurrentSecondaryClockTime() =>
        TimeZoneInfo.ConvertTime(App.NtpTimeService.GetCurrentTime(), _secondaryTimeZone).DateTime;

    internal static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return TimeZoneInfo.Local;

        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch { return TimeZoneInfo.Local; }
    }

    private void ConfigureTrayIcon()
    {
        _trayIcon = new TaskbarIcon
        {
            IconSource = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/flipclock.ico")),
            ToolTipText = "AuDesktopClock",
            MenuActivation = PopupActivationMode.RightClick,
            ContextMenu = ContextMenu,
        };
        _trayIcon.TrayLeftMouseUp += (_, _) => BringToFront();
        _trayIcon.TrayLeftMouseDoubleClick += (_, _) => ToggleClickThrough();

        try { _trayIcon.ForceCreate(enablesEfficiencyMode: false); }
        catch (InvalidOperationException) { }
    }

    private void ToggleClickThrough()
    {
        _s.ClickThrough = !_s.ClickThrough;
        if (_s.ClickThrough) EndPeek();
        ApplyClickThrough();
        SaveState();
    }

    private void ToggleClockVisibility()
    {
        if (Visibility == Visibility.Visible)
        {
            EndPeek();
            Hide();
        }
        else
        {
            BringToFront();
        }
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        bool transparent = _s.ClickThrough || _peeking;
        long next = transparent ? (ex | Native.WS_EX_TRANSPARENT) : (ex & ~Native.WS_EX_TRANSPARENT);
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(next));
    }

    private void RegisterHotkeys()
    {
        UnregisterHotkeys();
        if (_hwnd == IntPtr.Zero || !_s.GlobalHotkeysEnabled)
        {
            HotkeyStatusMessage = "Atajos globales desactivados.";
            return;
        }

        var failed = new List<string>();
        TryRegister(HotkeyIdToggleVisible, _s.HotkeyToggleVisible, "Mostrar/ocultar");
        TryRegister(HotkeyIdToggleClickThrough, _s.HotkeyToggleClickThrough, "Click-through");
        TryRegister(HotkeyIdOpenSettings, _s.HotkeyOpenSettings, "Configuración");

        HotkeyStatusMessage = failed.Count == 0
            ? "Atajos activos en todo el sistema."
            : $"No se pudieron registrar (en uso por otra app): {string.Join(", ", failed)}.";

        void TryRegister(int id, string chord, string label)
        {
            if (!GlobalHotkeys.TryParse(chord, out uint mods, out uint vk)
                || !Native.RegisterHotKey(_hwnd, id, mods | Native.MOD_NOREPEAT, vk))
            {
                failed.Add($"{label} ({chord})");
            }
        }
    }

    private void UnregisterHotkeys()
    {
        if (_hwnd == IntPtr.Zero) return;
        Native.UnregisterHotKey(_hwnd, HotkeyIdToggleVisible);
        Native.UnregisterHotKey(_hwnd, HotkeyIdToggleClickThrough);
        Native.UnregisterHotKey(_hwnd, HotkeyIdOpenSettings);
    }

    private void StartPeek()
    {
        if (_peeking || _hwnd == IntPtr.Zero) return;
        _peeking = true;
        if (!_hiddenForFullScreen)
            Opacity = Math.Clamp(_s.HoverPeekOpacity, 0.10, 0.60);
        ApplyClickThrough();
        _peekTimer.Start();
    }

    private void EndPeek()
    {
        if (!_peeking) return;
        _peeking = false;
        _peekTimer.Stop();
        ApplyClickThrough();
        if (!_hiddenForFullScreen)
            Opacity = Math.Clamp(_s.ClockOpacity, 0.25, 1.0);
    }

    private void CheckPeek()
    {
        if (!_peeking)
        {
            _peekTimer.Stop();
            return;
        }

        bool ctrlHeld = (Native.GetKeyState(Native.VK_CONTROL) & 0x8000) != 0;
        if (!_s.HoverPeekEnabled || !Topmost || _s.ClickThrough || _setting || _ringing || ctrlHeld || _hwnd == IntPtr.Zero)
        {
            EndPeek();
            return;
        }

        if (!Native.GetCursorPos(out var p) || !Native.GetWindowRect(_hwnd, out var r)
            || p.X < r.Left || p.X >= r.Right || p.Y < r.Top || p.Y >= r.Bottom)
        {
            EndPeek();
        }
    }

    // ---------- time ----------

    private void Tick()
    {
        if (_closed) return;
        var now = CurrentClockTime();
        FlapModule.FrameRate = _face.Seconds ? 30 : 60;
        if (_soundMode == "hour")
        {
            // only the cards that turn at the full hour are heard; switched off again a moment later
            bool fullHour = now.Minute == 0 && now.Second == 0;
            FlapSound.Enabled = fullHour;
            _hourOff.Stop();
            if (fullHour) _hourOff.Start();
        }
        if (!_setting) _face.SetTime(now); // while the alarm is being set the cards show the alarm time
        if (_s.ShowSecondaryClock) _face.SetSecondaryClock(_s.SecondaryClockLabel, CurrentSecondaryClockTime());
        KeepOnTop();
        CheckAlarm(now);
        // Sleep until the next change: the next full second with seconds shown, otherwise the next full minute.
        // Between changes the clock does nothing at all.
        double ms = _face.Seconds
            ? 1000 - now.Millisecond
            : 60000 - (now.Second * 1000 + now.Millisecond);
        _timer.Interval = TimeSpan.FromMilliseconds(ms + 12);
        _timer.Start();

        // With the sound on, wake the sound stream a moment before the next change, so the first clack
        // is on time. (With seconds shown the stream simply stays open between the seconds.)
        _warmTimer.Stop();
        double toNextMinute = 60000 - (now.Second * 1000 + now.Millisecond);
        bool clackAtNextMinute = (_soundMode == "flip" && !_face.Seconds)
                                 || (_soundMode == "hour" && now.AddMinutes(1).Minute == 0);
        if (clackAtNextMinute)
        {
            _warmTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, toNextMinute - FlapSound.WarmUpMs));
            _warmTimer.Start();
        }

        // The same for the alarm, which must sound even with the flap sound off:
        // if it is due at the next full minute, wake the stream shortly before.
        _alarmWarmTimer.Stop();
        var next = now.AddMinutes(1);
        if (_s.AlarmOn && next.Hour == _s.AlarmHour && next.Minute == _s.AlarmMinute)
        {
            double toMinute = 60000 - (now.Second * 1000 + now.Millisecond);
            _alarmWarmTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, toMinute - FlapSound.WarmUpMs));
            _alarmWarmTimer.Start();
        }
    }

    // ---------- alarm ----------

    /// <summary>Ring when the alarm minute begins. A minute that passed while the PC slept is not made up for.</summary>
    private void CheckAlarm(DateTime now)
    {
        if (!_s.AlarmOn || _ringing || _setting) return;
        if (now.Hour != _s.AlarmHour || now.Minute != _s.AlarmMinute || now.Second > 2) return;
        string key = now.ToString("yyyyMMddHHmm");
        if (key == _lastRung) return;
        _lastRung = key;
        StartRinging();
    }

    private void StartRinging()
    {
        _ringing = true;
        _ringLeft = 60; // one minute, then it stops by itself: nobody may be there to switch it off
        RingOnce();
        _ringTimer.Start();
    }

    private void RingTick()
    {
        if (--_ringLeft <= 0)
        {
            StopRinging();
            return;
        }
        RingOnce();
    }

    /// <summary>One second of alarm: four beeps, and digits, dots and bell red for the first half second.</summary>
    private void RingOnce()
    {
        AlarmSound.RingOneSecond();
        _face.SetAlarmFlash(true);
        _flashOff.Stop();
        _flashOff.Start();
    }

    private void StopRinging()
    {
        _ringing = false;
        _ringTimer.Stop();
        _flashOff.Stop();
        _face.SetAlarmFlash(false);
        UpdateTaskbarAnchor(); // anything held back while it rang
    }

    /// <summary>Show the alarm time on the cards so it can be changed.</summary>
    internal void EnterSetMode()
    {
        if (_ringing) StopRinging();
        if (!_setting)
        {
            // remember how it was, for Cancel
            _prevHour = _s.AlarmHour;
            _prevMinute = _s.AlarmMinute;
        }
        if (_face.Compact)
        {
            // The compact clock has no room for buttons and arrows: grow to the full form for setting,
            // and go back to exactly the same small clock afterwards.
            _compactReturn = (_scale, Left, Top);
            _scale = Math.Max(_scale, 0.7);
            SwitchLayout(compact: false);
            FitOnScreen();
        }
        _setting = true;
        _face.SetSetMode(true);
        _face.ShowAlarmDigits(_s.AlarmHour, _s.AlarmMinute, turn: true);
        _setIdle.Stop();
        _setIdle.Start();
    }

    /// <summary>After setting the alarm: if the clock was compact before, make it compact again, same size and place.</summary>
    private void LeaveSetLayout()
    {
        if (_compactReturn is not { } back) return;
        _compactReturn = null;
        _scale = back.scale;
        SwitchLayout(compact: true);
        Left = back.left;
        Top = back.top;
    }

    /// <summary>Back to the clock, alarm as it was before.</summary>
    private void CancelSet()
    {
        if (!_setting) return;
        _setIdle.Stop();
        _setting = false;
        _s.AlarmHour = _prevHour;
        _s.AlarmMinute = _prevMinute;
        _face.SetSetMode(false);
        LeaveSetLayout();
        _face.SetAlarm(_s.AlarmOn, _s.AlarmHour, _s.AlarmMinute);
        Tick();
        UpdateTaskbarAnchor();
    }

    /// <summary>Done setting: the alarm is on, the cards turn back to the time.</summary>
    private void ConfirmSet()
    {
        if (!_setting) return;
        _setIdle.Stop();
        _setting = false;
        _s.AlarmOn = true;
        _face.SetSetMode(false);
        LeaveSetLayout();
        _face.SetAlarm(true, _s.AlarmHour, _s.AlarmMinute);
        SaveState();
        Tick();
        UpdateTaskbarAnchor();
    }

    internal void SetAlarmOn(bool on)
    {
        if (_setting)
        {
            _setIdle.Stop();
            _setting = false;
            _face.SetSetMode(false);
            LeaveSetLayout();
        }
        if (!on && _ringing) StopRinging();
        _s.AlarmOn = on;
        _face.SetAlarm(on, _s.AlarmHour, _s.AlarmMinute);
        SaveState();
        Tick();
    }

    /// <summary>Which digit of the alarm time is under the mouse: 0 and 1 hours, 2 and 3 minutes, -1 none.</summary>
    private int AlarmDigitAt(Point onFace)
    {
        for (int i = 0; i < 4; i++)
        {
            var r = _face.DigitRect(i);
            r.Inflate(4, 0);
            if (r.Contains(onFace)) return i;
        }
        return -1;
    }

    /// <summary>Change the alarm time: hours by one, minutes by one, the tens-of-minutes digit by ten.</summary>
    private void AdjustAlarm(int digit, int direction)
    {
        if (digit < 2)
        {
            _s.AlarmHour = (_s.AlarmHour + direction + 24) % 24;
        }
        else
        {
            int step = digit == 2 ? 10 : 1;
            _s.AlarmMinute = (_s.AlarmMinute + direction * step + 60) % 60;
        }
        _face.ShowAlarmDigits(_s.AlarmHour, _s.AlarmMinute, turn: direction > 0);
        _setIdle.Stop();
        _setIdle.Start();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_setting) return;
        int digit = AlarmDigitAt(e.GetPosition(_face));
        if (digit >= 0) AdjustAlarm(digit, e.Delta > 0 ? 1 : -1);
    }

    private void TrimSoon(int ms)
    {
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (!_resizing) Native.TrimMemory();
        };
        t.Start();
    }

    // ---------- size and place ----------

    private void ApplyScale()
    {
        Width = _face.DesignW * _scale;
        Height = _face.DesignH * _scale;
        SharpenCache();
    }

    /// <summary>Repaint the clock's stored pictures for the size it has now (see Look.Cache).</summary>
    private void SharpenCache()
    {
        double dpi = _hwnd != IntPtr.Zero ? VisualTreeHelper.GetDpi(this).DpiScaleX : 1.5;
        Look.SetCacheScale(_scale * dpi);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Look.SetCacheScale(_scale * newDpi.DpiScaleX);
    }

    private void PlaceOnScreen()
    {
        if (_s.Left is double l && _s.Top is double t)
        {
            Left = l;
            Top = t;
            KeepVisible();
        }
        else
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 8;
            Top = wa.Top + 8;
        }
    }

    /// <summary>Never let the clock end up outside every screen (monitor unplugged, resolution changed).</summary>
    private void KeepVisible()
    {
        double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
        double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
        const double keep = 80;
        if (Left + Width < vl + keep) Left = vl;
        if (Left > vr - keep) Left = vr - Width;
        if (Top + Height < vt + keep) Top = vt;
        if (Top > vb - keep) Top = vb - Height;
    }

    private void SaveState()
    {
        CaptureState();
        _s.Save();
    }

    /// <summary>
    /// For the values a slider changes on every tick: the clock keeps up, the file is written once the drag pauses.
    /// </summary>
    private void SaveStateSoon()
    {
        CaptureState();
        _s.SaveSoon();
    }

    private void CaptureState()
    {
        _s.Left = Left;
        _s.Top = Top;
        _s.Scale = _scale;
        _s.Topmost = Topmost;
        _s.Seconds = _face.Seconds;
        _s.Hour12 = _face.Hour12;
        if (_compactReturn == null) _s.Compact = _face.Compact; // not while it is only enlarged for setting the alarm
        _s.SoundMode = _soundMode;
        _s.Sound = _soundMode != "off"; // read by versions before 1.2
        _s.Style = Look.T.Name;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // a widget does not belong in Alt+Tab
        long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW));
        ApplyClickThrough();

        SharpenCache(); // now the real screen scaling is known
        Dispatcher.BeginInvoke(UpdateTaskbarAnchor); // it may have been left lying on the taskbar

        // Windows can take "always on top" away from a window (for example when the desktop is shown).
        // Watch for that and take it back at once.
        HwndSource.FromHwnd(_hwnd)?.AddHook(OnWindowMessage);
        RegisterHotkeys();

        // The clock must not have a button on the taskbar (see TaskbarButton). Say so once the window is
        // on screen, and again whenever it gets the keyboard, in case Windows adds a button at that moment.
        ContentRendered += (_, _) => RemoveTaskbarButtonSoon();
        Activated += (_, _) => TaskbarButton.Remove(_hwnd);
    }

    /// <summary>Windows sends this to every window when the taskbar has been built anew (Explorer restarted).</summary>
    private static readonly int TaskbarCreated = (int)Native.RegisterWindowMessage("TaskbarCreated");

    /// <summary>Now, and once more a moment later: Windows builds its taskbar buttons shortly after a window appears.</summary>
    private void RemoveTaskbarButtonSoon()
    {
        if (_closed) return;
        TaskbarButton.Remove(_hwnd);
        var again = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1.5) };
        again.Tick += (_, _) =>
        {
            again.Stop();
            if (!_closed) TaskbarButton.Remove(_hwnd);
        };
        again.Start();
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case HotkeyIdToggleVisible:
                    ToggleClockVisibility();
                    handled = true;
                    break;
                case HotkeyIdToggleClickThrough:
                    ToggleClickThrough();
                    handled = true;
                    break;
                case HotkeyIdOpenSettings:
                    OpenSettings();
                    handled = true;
                    break;
            }
            if (handled) return IntPtr.Zero;
        }

        if (msg == Native.WM_WINDOWPOSCHANGED && Topmost && !_fixingTop && !HasTopmostFlag())
            Dispatcher.BeginInvoke(KeepOnTop);

        if (TaskbarCreated != 0 && msg == TaskbarCreated) Dispatcher.BeginInvoke(RemoveTaskbarButtonSoon);

        if (msg == Native.WM_MOVING && SnapToCentre(lParam))
        {
            handled = true;
            return new IntPtr(1);
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// While the clock is dragged: when its middle comes close to the middle of the screen it is on,
    /// it catches there. Left-right and up-down are caught separately, so it can sit centred horizontally
    /// and still be slid freely up and down. Holding Ctrl places it freely.
    /// </summary>
    private bool SnapToCentre(IntPtr movingRect)
    {
        if ((Native.GetKeyState(Native.VK_CONTROL) & 0x8000) != 0) return false;

        var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.RECT>(movingRect);
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST), ref info)) return false;

        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        int cx = r.Left + w / 2, cy = r.Top + h / 2;
        int screenX = (info.rcMonitor.Left + info.rcMonitor.Right) / 2, screenY = (info.rcMonitor.Top + info.rcMonitor.Bottom) / 2;
        int reach = (int)(14 * VisualTreeHelper.GetDpi(this).DpiScaleX);

        bool caught = false;
        if (Math.Abs(cx - screenX) <= reach)
        {
            r.Left = screenX - w / 2;
            r.Right = r.Left + w;
            caught = true;
        }
        if (Math.Abs(cy - screenY) <= reach)
        {
            r.Top = screenY - h / 2;
            r.Bottom = r.Top + h;
            caught = true;
        }
        if (caught) System.Runtime.InteropServices.Marshal.StructureToPtr(r, movingRect, false);
        return caught;
    }

    private bool HasTopmostFlag() =>
        (Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64() & Native.WS_EX_TOPMOST) != 0;

    /// <summary>
    /// If "always on top" is chosen, make sure it is really so: the flag is set and the clock is in front.
    /// Runs at every change of the display. Left alone while the menu is open or the mouse is on the clock,
    /// so it never jumps in front of its own menu or tooltip.
    /// </summary>
    private void KeepOnTop()
    {
        if (!Topmost || _hwnd == IntPtr.Zero || _resizing) return;
        if (ContextMenu is { IsOpen: true } || IsMouseOver) return;
        _fixingTop = true;
        try
        {
            const uint keep = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            // Only ever ask for "topmost". Never take the clock out of the topmost group, not even for a
            // moment: Windows would take a window's owner out with it, and on the taskbar that owner is
            // the taskbar itself.
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, keep);
        }
        finally { _fixingTop = false; }
    }

    // ---------- sitting on the taskbar ----------

    private IntPtr _anchoredTo = IntPtr.Zero;
    private DispatcherTimer? _taskbarWatch;

    /// <summary>
    /// When the taskbar is clicked, Windows lifts it into a layer above every normal program, and a clock
    /// lying on it would vanish until another window is clicked. The one thing Windows always keeps in front
    /// of a window is a window "owned" by it. So while the clock lies on a taskbar (and always-on-top is on),
    /// it is made that taskbar's owned window; as soon as it is moved away, it is released again.
    /// </summary>
    private void UpdateTaskbarAnchor()
    {
        if (_closed || _reopening || _hwnd == IntPtr.Zero) return;
        IntPtr want = Topmost ? TaskbarUnderClock() : IntPtr.Zero;
        _anchoredTo = want;

        // Left the taskbar after having been attached to it. When Start or Task View opens, Windows lifts the
        // taskbar into a layer above all normal programs and takes its attached windows along; the clock then
        // stays in that layer (measured on Windows 11, build 26300), and a program cannot leave it by itself.
        // That is what keeps it visible on the taskbar. Away from the taskbar it must be a normal window
        // again, so the window is opened afresh. Not while the alarm rings or is being set: done right after.
        if (want == IntPtr.Zero && _wasAnchored && !_ringing && !_setting)
        {
            _reopening = true;
            _taskbarWatch?.Stop();
            Dispatcher.BeginInvoke(Close); // App opens a new window with the saved place and size
            return;
        }
        // Only while it lies on a taskbar: look three times a second whether the taskbar has pushed in front
        // (Windows gives no signal for that), and come back. Anywhere else this watch does not run.
        if (want != IntPtr.Zero)
        {
            if (_taskbarWatch == null)
            {
                _taskbarWatch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
                _taskbarWatch.Tick += (_, _) =>
                {
                    if (!_hiddenForFullScreen && CoveredAtCentre()) KeepOnTop();
                };
            }
            _taskbarWatch.Start();
        }
        else
        {
            _taskbarWatch?.Stop();
        }

        // Ask Windows who really owns the window, every time. Windows can refuse the request (seen while
        // Task View was open), and then only what was asked for would be remembered, not what is true.
        IntPtr real = Native.GetWindow(_hwnd, Native.GW_OWNER);
        if (real == want) return;
        if (want == IntPtr.Zero && real != _ownerWeSet) return; // an owner this clock did not set: not ours to remove
        var helper = new WindowInteropHelper(this);
        if (helper.Owner != want) helper.Owner = want; // through WPF, so that WPF does not put its own idea back
        if (Native.GetWindow(_hwnd, Native.GW_OWNER) != want)
            Native.SetWindowLongPtr(_hwnd, Native.GWLP_HWNDPARENT, want);
        _ownerWeSet = want;
        if (want != IntPtr.Zero && Native.GetWindow(_hwnd, Native.GW_OWNER) == want) _wasAnchored = true;
        if (Topmost) KeepOnTop();
    }

    private IntPtr _ownerWeSet = IntPtr.Zero;

    // ---------- "Put on the taskbar" in the menu ----------

    private const double BarFill = 0.75; // share of the taskbar's thickness that the clock takes
    private const double BarEdge = 16;   // distance from the end of the taskbar

    private bool OnTaskbar => _hwnd != IntPtr.Zero && TaskbarUnderClock() != IntPtr.Zero;

    /// <summary>
    /// Make the clock small (cards only) and lay it on the taskbar of the screen it is on, at the end where
    /// Windows shows its own clock. Where it was before is remembered for the way back.
    /// </summary>
    private void PutOnTaskbar()
    {
        if (_hwnd == IntPtr.Zero) return;
        IntPtr bar = TaskbarOfMyScreen();
        if (bar == IntPtr.Zero || !BarIsShowing(bar)) return; // no taskbar, or one that hides itself
        if (_setting) CancelSet();

        if (!OnTaskbar)
        {
            _s.BackLeft = Left;
            _s.BackTop = Top;
            _s.BackScale = _scale;
            _s.BackCompact = _face.Compact;
        }
        PlaceOnBar(bar);
        if (!Topmost) SetTopmost(true); // otherwise the taskbar would cover it at once
        // The taskbar may be on a screen with another scaling: measure once more after the move.
        Dispatcher.BeginInvoke(() =>
        {
            if (_closed) return;
            PlaceOnBar(bar);
            SaveState();
            UpdateTaskbarAnchor();
            TrimSoon(1500);
        }, DispatcherPriority.Background);
    }

    private void PlaceOnBar(IntPtr bar)
    {
        if (!Native.GetWindowRect(bar, out var b)) return;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double l = b.Left / dpi, t = b.Top / dpi, r = b.Right / dpi, bottom = b.Bottom / dpi;
        bool flat = r - l >= bottom - t; // the usual taskbar along the bottom (or top) edge
        if (!_face.Compact) SwitchLayout(compact: true);
        _scale = Math.Clamp(flat ? (bottom - t) * BarFill / _face.DesignH : (r - l) * 0.86 / _face.DesignW, MinScale, MaxScale);
        ApplyScale();
        if (flat)
        {
            Left = r - Width - BarEdge;
            Top = (t + bottom) / 2 - Height / 2;
        }
        else
        {
            Left = (l + r) / 2 - Width / 2;
            Top = bottom - Height - BarEdge;
        }
    }

    /// <summary>Back to where the clock was before "Put on the taskbar"; if that is not known, the normal clock top right.</summary>
    private void TakeOffTaskbar()
    {
        if (_setting) CancelSet();
        bool compact = _s.BackCompact ?? false;
        if (_face.Compact != compact) SwitchLayout(compact);
        _scale = _s.BackScale is double s ? Math.Clamp(s, MinScale, MaxScale) : Settings.DefaultScale;
        ApplyScale();
        if (_s.BackLeft is double left && _s.BackTop is double top)
        {
            Left = left;
            Top = top;
            KeepVisible();
        }
        else
        {
            FitOnScreen(); // stay on the screen it is on
            var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (Native.GetWindowRect(_hwnd, out var c)
                && Native.GetMonitorInfo(Native.MonitorFromRect(ref c, Native.MONITOR_DEFAULTTONEAREST), ref info))
            {
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                Left = info.rcWork.Right / dpi - Width - 8;
                Top = info.rcWork.Top / dpi + 8;
            }
        }
        _s.BackLeft = _s.BackTop = _s.BackScale = null;
        _s.BackCompact = null;
        SaveState();
        UpdateTaskbarAnchor();
        TrimSoon(1500);
    }

    /// <summary>The taskbar on the screen the clock is on; if that screen has none, the main one.</summary>
    private IntPtr TaskbarOfMyScreen()
    {
        if (!Native.GetWindowRect(_hwnd, out var c)) return IntPtr.Zero;
        IntPtr mine = Native.MonitorFromRect(ref c, Native.MONITOR_DEFAULTTONEAREST);
        IntPtr main = Native.FindWindowByClass("Shell_TrayWnd", IntPtr.Zero);
        if (OnMine(main)) return main;
        IntPtr other = IntPtr.Zero;
        for (int i = 0; i < 8; i++)
        {
            other = Native.FindWindowEx(IntPtr.Zero, other, "Shell_SecondaryTrayWnd", IntPtr.Zero);
            if (other == IntPtr.Zero) break;
            if (OnMine(other)) return other;
        }
        return main;

        bool OnMine(IntPtr bar) =>
            bar != IntPtr.Zero && Native.GetWindowRect(bar, out var b)
            && Native.MonitorFromRect(ref b, Native.MONITOR_DEFAULTTONEAREST) == mine;
    }

    /// <summary>False for a taskbar that is slid out of the screen (the "hide automatically" setting).</summary>
    private static bool BarIsShowing(IntPtr bar)
    {
        if (!Native.GetWindowRect(bar, out var b)) return false;
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromRect(ref b, Native.MONITOR_DEFAULTTONEAREST), ref info)) return false;
        var m = info.rcMonitor;
        const int slack = 4;
        return b.Left >= m.Left - slack && b.Top >= m.Top - slack && b.Right <= m.Right + slack && b.Bottom <= m.Bottom + slack;
    }

    /// <summary>The taskbar (main or on a second screen) that the middle of the clock lies on, if any.</summary>
    private IntPtr TaskbarUnderClock()
    {
        if (!Native.GetWindowRect(_hwnd, out var c)) return IntPtr.Zero;
        int cx = (c.Left + c.Right) / 2, cy = (c.Top + c.Bottom) / 2;

        IntPtr main = Native.FindWindowByClass("Shell_TrayWnd", IntPtr.Zero);
        if (Contains(main)) return main;
        IntPtr other = IntPtr.Zero;
        for (int i = 0; i < 8; i++)
        {
            other = Native.FindWindowEx(IntPtr.Zero, other, "Shell_SecondaryTrayWnd", IntPtr.Zero);
            if (other == IntPtr.Zero) break;
            if (Contains(other)) return other;
        }
        return IntPtr.Zero;

        bool Contains(IntPtr bar) =>
            bar != IntPtr.Zero && Native.GetWindowRect(bar, out var b)
            && cx >= b.Left && cx < b.Right && cy >= b.Top && cy < b.Bottom;
    }

    /// <summary>Is some other window in front of the middle of the clock?</summary>
    private bool CoveredAtCentre()
    {
        if (!Native.GetWindowRect(_hwnd, out var r)) return false;
        var p = new Native.POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
        IntPtr top = Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT);
        return top != IntPtr.Zero && top != _hwnd;
    }

    public void BringToFront()
    {
        Visibility = Visibility.Visible;
        Show();
        Activate();
        if (!Topmost)
        {
            Topmost = true;
            Topmost = false;
        }
    }

    // ---------- mouse: move, scale, pin ----------

    /// <summary>Which edge or corner of the housing the mouse is on: -1 / 0 / +1 per axis.</summary>
    private (int x, int y) Zone(Point p)
    {
        double k = ActualWidth / _face.DesignW;
        var h = _face.Housing;
        double l = h.Left * k, t = h.Top * k, r = h.Right * k, b = h.Bottom * k;
        double edge = Math.Clamp(7 * k + 3, 6, 12), corner = Math.Clamp(16 * k + 4, 14, 26);
        // a very small clock must keep a middle that can be grabbed for moving
        edge = Math.Min(edge, (b - t) * 0.16);
        corner = Math.Min(corner, (b - t) * 0.32);

        bool nearL = p.X < l + edge, nearR = p.X > r - edge, nearT = p.Y < t + edge, nearB = p.Y > b - edge;
        bool cornL = p.X < l + corner, cornR = p.X > r - corner, cornT = p.Y < t + corner, cornB = p.Y > b - corner;

        if (cornL && cornT) return (-1, -1);
        if (cornR && cornT) return (1, -1);
        if (cornL && cornB) return (-1, 1);
        if (cornR && cornB) return (1, 1);
        if (nearL) return (-1, 0);
        if (nearR) return (1, 0);
        if (nearT) return (0, -1);
        if (nearB) return (0, 1);
        return (0, 0);
    }

    private bool OverPin(MouseEventArgs e) => _face.PinRect.Contains(e.GetPosition(_face));
    private bool OverBell(MouseEventArgs e) => _face.BellRect.Contains(e.GetPosition(_face));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        if (_ringing)
        {
            StopRinging(); // any click on the clock silences the alarm; it stays set for tomorrow
            return;
        }

        if (!_setting && OverPin(e))
        {
            SetTopmost(!Topmost);
            return;
        }

        if (!_setting && OverBell(e))
        {
            // bell: off -> set the time; on -> off
            if (_s.AlarmOn) SetAlarmOn(false);
            else EnterSetMode();
            return;
        }

        if (_setting)
        {
            var p = e.GetPosition(_face);
            if (_face.DoneRect.Contains(p))
            {
                ConfirmSet();
                return;
            }
            if (_face.CancelRect.Contains(p))
            {
                CancelSet();
                return;
            }
            int digit = AlarmDigitAt(p);
            if (digit >= 0)
            {
                // upper half of a card: up, lower half: down
                var r = _face.DigitRect(digit);
                AdjustAlarm(digit, p.Y < r.Top + r.Height / 2 ? 1 : -1);
                return;
            }
        }

        var (zx, zy) = Zone(e.GetPosition(this));
        if (zx != 0 || zy != 0)
        {
            _dirX = zx;
            _dirY = zy;
            Native.GetCursorPos(out _startCursor);
            Native.GetWindowRect(_hwnd, out _startRect);
            _resizing = true;
            CaptureMouse();
            return;
        }

        try { DragMove(); } catch (InvalidOperationException) { }
        _snapped = false;
        SaveState();
        UpdateTaskbarAnchor(); // dropped onto a taskbar, or taken off one
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_resizing)
        {
            ResizeToCursor();
            return;
        }

        var onFace = e.GetPosition(_face);
        bool pin = !_setting && OverPin(e), bell = !_setting && OverBell(e);
        bool done = _setting && _face.DoneRect.Contains(onFace), cancel = _setting && _face.CancelRect.Contains(onFace);
        _face.SetPinHover(pin);
        _face.SetBellHover(bell);
        _face.SetSetButtonsHover(done, cancel);
        if (pin || bell || done || cancel || (_setting && AlarmDigitAt(onFace) >= 0))
        {
            Cursor = Cursors.Hand;
            return;
        }

        var (zx, zy) = Zone(e.GetPosition(this));
        Cursor = (zx, zy) switch
        {
            (0, 0) => Cursors.Arrow,
            (_, 0) => Cursors.SizeWE,
            (0, _) => Cursors.SizeNS,
            _ => zx * zy > 0 ? Cursors.SizeNWSE : Cursors.SizeNESW,
        };
    }

    /// <summary>Scale the whole clock while an edge or corner is dragged. The opposite side stays where it is.</summary>
    private void ResizeToCursor()
    {
        Native.GetCursorPos(out var c);
        double mx = c.X - _startCursor.X, my = c.Y - _startCursor.Y;
        double w0 = _startRect.Right - _startRect.Left, h0 = _startRect.Bottom - _startRect.Top;
        double aspect = w0 / h0;

        double byX = w0 + _dirX * mx, byY = (h0 + _dirY * my) * aspect, w;
        if (_dirX != 0 && _dirY != 0) w = Math.Abs(byX - w0) >= Math.Abs(byY - w0) ? byX : byY;
        else if (_dirX != 0) w = byX;
        else w = byY;

        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        w = Math.Clamp(w, _face.DesignW * MinScale * dpi, _face.DesignW * MaxScale * dpi);
        double h = w / aspect;

        double x = _dirX < 0 ? _startRect.Right - w : _dirX == 0 ? _startRect.Left + (w0 - w) / 2 : _startRect.Left;
        double y = _dirY < 0 ? _startRect.Bottom - h : _dirY == 0 ? _startRect.Top + (h0 - h) / 2 : _startRect.Top;

        Native.SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y),
            (int)Math.Round(w), (int)Math.Round(h), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_resizing) return;
        _resizing = false;
        ReleaseMouseCapture();
        _scale = Math.Clamp(ActualWidth / _face.DesignW, MinScale, MaxScale);
        // made very small: cards only. Made clearly bigger again: the full clock.
        if (!_setting && !_face.Compact && _scale < CompactBelow) SwitchLayout(compact: true);
        else if (!_setting && _face.Compact && _scale > FullAbove) SwitchLayout(compact: false);
        SharpenCache(); // while dragging the stored pictures are only stretched; now make them sharp again
        SaveState();
        TrimSoon(1500);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_resizing) return;
        _resizing = false;
        _scale = Math.Clamp(ActualWidth / _face.DesignW, MinScale, MaxScale);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _face.SetHover(true);
        if (_s.HoverPeekEnabled && Topmost && !_s.ClickThrough && !_setting && !_ringing && !_resizing
            && ContextMenu is not { IsOpen: true }
            && (Native.GetKeyState(Native.VK_CONTROL) & 0x8000) == 0)
        {
            StartPeek();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_resizing) return;
        _face.SetHover(false);
        _face.SetPinHover(false);
        _face.SetBellHover(false);
    }

    /// <summary>After the face was rebuilt (seconds, colour): put the alarm display back.</summary>
    private void RestoreAlarmDisplay()
    {
        _setIdle.Stop();
        _setting = false;
        _face.SetAlarm(_s.AlarmOn, _s.AlarmHour, _s.AlarmMinute);
    }

    // ---------- options ----------

    /// <summary>Flap sound: "flip" = every card, "hour" = only the cards that turn at the full hour, "off".</summary>
    private void ApplySoundMode()
    {
        if (_soundMode == "flip")
        {
            FlapClips.Enable(true);
        }
        else
        {
            FlapSound.Enabled = false;                   // "hour" switches it on for a moment at each full hour
            if (_soundMode == "hour") FlapClips.Prepare(); // have the clacks loaded by then
        }
    }

    internal void SetSoundMode(string mode)
    {
        _soundMode = mode;
        ApplySoundMode();
        ShowSoundMode();
        SaveState();
        Tick(); // the wake-up of the sound stream depends on the mode
    }

    private void ShowSoundMode()
    {
        _miSoundFlip.IsChecked = _soundMode == "flip";
        _miSoundHour.IsChecked = _soundMode == "hour";
        _miSoundOff.IsChecked = _soundMode == "off";
    }

    internal void SetTopmost(bool on)
    {
        // On the taskbar the clock only shows while it is "always on top": the taskbar would cover it.
        // So switching that off there first takes the clock back to where it was before.
        if (!on && OnTaskbar) TakeOffTaskbar();
        Topmost = on;
        _face.Pinned = on;
        _miTop.IsChecked = on;
        if (on)
        {
            _guardTimer.Start();
        }
        else
        {
            EndPeek();
            _guardTimer.Stop();
            ShowAfterFullScreen();
        }
        UpdateTaskbarAnchor();
        SaveState();
    }

    /// <summary>
    /// Only while "always on top" is chosen, every two seconds:
    /// - a full-screen program (film, game, presentation) is running: get out of its way;
    /// - otherwise make sure the clock is really in front. The taskbar is itself "always on top"
    ///   and pushes in front when it is clicked, which matters for a clock sitting on it.
    /// </summary>
    private void GuardTopmost()
    {
        if (!Topmost)
        {
            _guardTimer.Stop();
            return;
        }
        bool fullScreen = Native.SHQueryUserNotificationState(out int state) == 0
                          && state is Native.QUNS_BUSY or Native.QUNS_RUNNING_D3D_FULL_SCREEN or Native.QUNS_PRESENTATION_MODE;
        // A clock dragged as big as its screen is itself what Windows calls a full-screen program.
        // It must not hide from itself (it would never come back).
        if (fullScreen && !_ringing && !CoversItsScreen())
        {
            if (!_hiddenForFullScreen)
            {
                _hiddenForFullScreen = true;
                Opacity = 0; // fully see-through: clicks go through it too
            }
            return;
        }
        ShowAfterFullScreen();
        UpdateTaskbarAnchor();
        KeepOnTop();
    }

    private bool CoversItsScreen()
    {
        if (_hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var r)) return false;
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST), ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    private void ShowAfterFullScreen()
    {
        if (!_hiddenForFullScreen) return;
        _hiddenForFullScreen = false;
        Opacity = Math.Clamp(_s.ClockOpacity, 0.25, 1.0);
    }

    /// <summary>Change between the full clock and the compact one (cards only). The cards keep their size and their middle stays put.</summary>
    private void SwitchLayout(bool compact)
    {
        double cx = Left + Width / 2, cy = Top + Height / 2;
        _face.Build(_face.Seconds, compact);
        _face.Pinned = Topmost;
        _face.SetAlarm(_s.AlarmOn, _s.AlarmHour, _s.AlarmMinute);
        _face.SetTimeInstant(CurrentClockTime());
        ApplyScale();
        Left = cx - Width / 2;
        Top = cy - Height / 2;
    }

    /// <summary>Move the window so that all of it is on the screen it is on (used when it grows for setting the alarm).</summary>
    private void FitOnScreen()
    {
        if (_hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var r)) return;
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST), ref info)) return;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double l = info.rcWork.Left / dpi, t = info.rcWork.Top / dpi, rr = info.rcWork.Right / dpi, b = info.rcWork.Bottom / dpi;
        if (Left + Width > rr) Left = rr - Width;
        if (Top + Height > b) Top = b - Height;
        if (Left < l) Left = l;
        if (Top < t) Top = t;
    }

    internal void SetSeconds(bool on)
    {
        _face.Build(on, _face.Compact);
        _face.Pinned = Topmost;
        RestoreAlarmDisplay();
        _face.SetTimeInstant(CurrentClockTime());
        ApplyScale();
        KeepVisible();
        _miSeconds.IsChecked = on;
        SaveState();
        Tick(); // the wake-up rhythm changes between seconds and minutes
    }

    /// <summary>Change between the 24-hour clock and the 12-hour clock with its AM/PM card.</summary>
    internal void SetHour12(bool on)
    {
        if (_setting) CancelSet();
        IntPtr bar = _hwnd != IntPtr.Zero ? TaskbarUnderClock() : IntPtr.Zero;
        _face.Build(_face.Seconds, _face.Compact, on);
        _face.Pinned = Topmost;
        RestoreAlarmDisplay();
        _face.SetTimeInstant(CurrentClockTime());
        ApplyScale();
        // The clock got wider or narrower. On the taskbar it stays at the end of the bar; anywhere else
        // it must not stick out of the screen.
        if (bar != IntPtr.Zero) PlaceOnBar(bar);
        else FitOnScreen();
        KeepVisible();
        _miHour12.IsChecked = on;
        SaveState();
    }

    // ---------- colours of the digits, the flaps and the frame ----------

    private bool WhiteLook => _look == Theme.White;

    /// <summary>The colours chosen for the look in use ("#RRGGBB"), or null for the look's own.</summary>
    private string? InkSetting
    {
        get => WhiteLook ? _s.DigitColorWhite : _s.DigitColor;
        set
        {
            if (WhiteLook) _s.DigitColorWhite = value;
            else _s.DigitColor = value;
        }
    }

    private string? FlapSetting
    {
        get => WhiteLook ? _s.FlapColorWhite : _s.FlapColor;
        set
        {
            if (WhiteLook) _s.FlapColorWhite = value;
            else _s.FlapColor = value;
        }
    }

    private string? FrameSetting
    {
        get => WhiteLook ? _s.FrameColorWhite : _s.FrameColor;
        set
        {
            if (WhiteLook) _s.FrameColorWhite = value;
            else _s.FrameColor = value;
        }
    }

    private static Color? Chosen(string? hex) => Hsv.TryHex(hex, out var c) ? c : null;

    /// <summary>Put a look and three colours in force. Null = the colour that belongs to the look.</summary>
    private static void Dress(Theme look, Color? digits, Color? flaps, Color? frame)
    {
        var t = look;
        if (flaps is Color flap) t = t.WithFlaps(flap);
        if (frame is Color body) t = t.WithFrame(body);
        Look.T = t;
        Look.CustomInk = digits is Color ink ? Look.Solid(ink) : null;
    }

    /// <summary>Put the look and the saved colours in force (before the face is built, or followed by a repaint).</summary>
    private void ApplyColors() => Dress(_look, Chosen(InkSetting), Chosen(FlapSetting), Chosen(FrameSetting));

    private void RememberColor(string? hex, string? before)
    {
        // only a colour that was changed in this visit counts as "chosen"
        if (hex == null || string.Equals(hex, before, StringComparison.OrdinalIgnoreCase)) return;
        _s.RecentColors.RemoveAll(c => string.Equals(c, hex, StringComparison.OrdinalIgnoreCase));
        _s.RecentColors.Insert(0, hex);
        if (_s.RecentColors.Count > Settings.RecentColorsKept)
            _s.RecentColors.RemoveRange(Settings.RecentColorsKept, _s.RecentColors.Count - Settings.RecentColorsKept);
    }

    /// <summary>
    /// Open the small colour chooser next to the clock. While it is open the clock shows every colour tried
    /// at once; Cancel puts the old ones back, Done keeps the new ones and adds them to the last five.
    /// </summary>
    internal void OpenColorChooser()
    {
        if (_colorWindow != null)
        {
            _colorWindow.Activate();
            return;
        }

        var recent = new List<Color>();
        foreach (string hex in _s.RecentColors)
            if (Hsv.TryHex(hex, out var rc)) recent.Add(rc);
        var look = _look;
        var ownFlap = ((GradientBrush)look.CardBottom).GradientStops[0].Color;
        var ownFrame = ((GradientBrush)look.Body).GradientStops[1].Color;
        var ownInk = ((SolidColorBrush)look.Digit).Color;

        var w = new ColorWindow(Chosen(InkSetting), Chosen(FlapSetting), Chosen(FrameSetting), ownFlap, ownFrame,
            flap => flap is Color f ? Theme.InkOn(f) : ownInk, recent)
        { Topmost = Topmost };
        if (IsVisible) w.Owner = this; // stays in front of the clock and closes with it
        _colorWindow = w;
        w.Changed += () =>
        {
            Dress(look, w.Digits, w.Flaps, w.Frame);
            _face.Repaint();
        };
        w.Closed += (_, _) =>
        {
            _colorWindow = null;
            if (w.Accepted && look == _look)
            {
                static string? Hex(Color? c) => c is Color color ? Hsv.Hex(color) : null;
                string? digits = Hex(w.Digits), flaps = Hex(w.Flaps), frame = Hex(w.Frame);
                RememberColor(frame, FrameSetting);
                RememberColor(flaps, FlapSetting);
                RememberColor(digits, InkSetting);
                InkSetting = digits;
                FlapSetting = flaps;
                FrameSetting = frame;
                if (_closed) _s.Save();
                else SaveState();
            }
            ApplyColors();
            _face.Repaint();
            if (!_closed) TrimSoon(1500);
        };

        // next to the clock: under it if there is room, otherwise above it
        double k = ActualWidth > 0 ? ActualWidth / _face.DesignW : _scale;
        var housing = new Rect(Left + _face.Housing.X * k, Top + _face.Housing.Y * k, _face.Housing.Width * k, _face.Housing.Height * k);
        var work = SystemParameters.WorkArea;
        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (_hwnd != IntPtr.Zero && Native.GetWindowRect(_hwnd, out var r)
            && Native.GetMonitorInfo(Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST), ref info))
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            work = new Rect(info.rcWork.Left / dpi, info.rcWork.Top / dpi,
                (info.rcWork.Right - info.rcWork.Left) / dpi, (info.rcWork.Bottom - info.rcWork.Top) / dpi);
        }
        w.PlaceNear(housing, work);
        w.Show();
        w.Activate();
    }

    internal void SetStyle(Theme theme)
    {
        _colorWindow?.Close(); // it shows the colours of the look that is being left
        _look = theme;
        ApplyColors();
        _face.Build(_face.Seconds, _face.Compact);
        _face.Pinned = Topmost;
        RestoreAlarmDisplay();
        _face.SetTimeInstant(CurrentClockTime());
        _miBlack.IsChecked = theme == Theme.Black;
        _miWhite.IsChecked = theme == Theme.White;
        SaveState();
    }

    internal void ResetSize()
    {
        _scale = Settings.DefaultScale;
        if (_face.Compact && !_setting) SwitchLayout(compact: false); // the normal size is the full clock
        else ApplyScale();
        FitOnScreen(); // it may have been lying on the taskbar
        KeepVisible();
        SaveState();
        UpdateTaskbarAnchor();
    }

    private static bool AutostartOn()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string;
        }
        catch { return false; }
    }

    /// <summary>
    /// If "Start with Windows" is ticked but still names another file (the old copy, after an update
    /// into a different folder), point it at the program that is running now. Otherwise the old version
    /// would come back at the next sign-in. Does nothing if the option is not ticked.
    /// </summary>
    private static void KeepAutostartCurrent()
    {
        try
        {
            if (Environment.ProcessPath is not string exe) return;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(RunName) is not string entry) return;
            string wanted = $"\"{exe}\"";
            if (!string.Equals(entry, wanted, StringComparison.OrdinalIgnoreCase)) key.SetValue(RunName, wanted);
        }
        catch { /* no access: leave it as it is */ }
    }

    private static void SetAutostart(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (on && Environment.ProcessPath is string exe) key.SetValue(RunName, $"\"{exe}\"");
            else key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch { /* no access: leave it as it is */ }
    }

    private ContextMenu BuildMenu()
    {
        _miTop = new MenuItem { Header = "Always on top", IsChecked = Topmost };
        _miTop.Click += (_, _) => SetTopmost(!Topmost);

        _miSeconds = new MenuItem { Header = "Show seconds", IsChecked = _face.Seconds };
        _miSeconds.Click += (_, _) => SetSeconds(!_face.Seconds);

        _miAutostart = new MenuItem { Header = "Start with Windows", IsChecked = AutostartOn() };
        _miAutostart.Click += (_, _) =>
        {
            SetAutostart(!AutostartOn());
            _miAutostart.IsChecked = AutostartOn();
        };

        _miSoundFlip = new MenuItem { Header = "Flap sound: every flip" };
        _miSoundFlip.Click += (_, _) => SetSoundMode("flip");
        _miSoundHour = new MenuItem { Header = "Flap sound: on the hour" };
        _miSoundHour.Click += (_, _) => SetSoundMode("hour");
        _miSoundOff = new MenuItem { Header = "Flap sound: off" };
        _miSoundOff.Click += (_, _) => SetSoundMode("off");
        ShowSoundMode();

        _miAlarm = new MenuItem { Header = "Alarm", IsChecked = _s.AlarmOn };
        _miAlarm.Click += (_, _) => SetAlarmOn(!_s.AlarmOn);
        var setAlarm = new MenuItem { Header = "Set alarm time" };
        setAlarm.Click += (_, _) => EnterSetMode();

        _miBlack = new MenuItem { Header = "Black", IsChecked = _look == Theme.Black };
        _miBlack.Click += (_, _) => SetStyle(Theme.Black);
        _miWhite = new MenuItem { Header = "White", IsChecked = _look == Theme.White };
        _miWhite.Click += (_, _) => SetStyle(Theme.White);
        var colors = new MenuItem { Header = "Colors\u2026" };
        colors.Click += (_, _) => OpenColorChooser();

        _miHour12 = new MenuItem { Header = "12-hour time", IsChecked = _face.Hour12 };
        _miHour12.Click += (_, _) => SetHour12(!_face.Hour12);

        _miTaskbar = new MenuItem { Header = "Put on the taskbar" };
        _miTaskbar.Click += (_, _) =>
        {
            if (OnTaskbar) TakeOffTaskbar();
            else PutOnTaskbar();
        };

        _miClickThrough = new MenuItem { Header = "Click-through", IsChecked = _s.ClickThrough };
        _miClickThrough.Click += (_, _) => ToggleClickThrough();

        _miUseNtp = new MenuItem { Header = "Use NTP time", IsChecked = _s.UseNtpTime };
        _miUseNtp.Click += (_, _) =>
        {
            _s.UseNtpTime = !_s.UseNtpTime;
            App.NtpTimeService.Configure(_s.UseNtpTime, _s.NtpServer);
            SaveState();
        };
        var syncNtp = new MenuItem { Header = "Sync NTP now" };
        syncNtp.Click += (_, _) => _ = App.NtpTimeService.SyncNowAsync();

        _miWeather = new MenuItem { Header = "Show weather", IsChecked = _s.ShowWeather };
        _miWeather.Click += (_, _) => SetShowWeather(!_s.ShowWeather);
        var weatherCity = new MenuItem { Header = "Weather city\u2026" };
        weatherCity.Click += (_, _) => OpenWeatherSettings();
        var refreshWeather = new MenuItem { Header = "Refresh weather" };
        refreshWeather.Click += (_, _) => _ = App.WeatherService.RefreshNowAsync();

        var reset = new MenuItem { Header = "Reset size" };
        reset.Click += (_, _) => ResetSize();

        var close = new MenuItem { Header = "Close" };
        close.Click += (_, _) =>
        {
            SaveState();
            App.Quitting = true;
            Application.Current.Shutdown();
        };

        var openSettings = new MenuItem { Header = "Configuración\u2026" };
        openSettings.Click += (_, _) => OpenSettings();

        var menu = new ContextMenu();
        menu.Items.Add(openSettings);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miTop);
        menu.Items.Add(_miTaskbar);
        menu.Items.Add(_miClickThrough);
        menu.Items.Add(_miSeconds);
        menu.Items.Add(_miHour12);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miUseNtp);
        menu.Items.Add(syncNtp);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miWeather);
        menu.Items.Add(weatherCity);
        menu.Items.Add(refreshWeather);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miSoundFlip);
        menu.Items.Add(_miSoundHour);
        menu.Items.Add(_miSoundOff);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miAlarm);
        menu.Items.Add(setAlarm);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miBlack);
        menu.Items.Add(_miWhite);
        menu.Items.Add(colors);
        menu.Items.Add(new Separator());
        menu.Items.Add(_miAutostart);
        menu.Items.Add(reset);
        menu.Items.Add(new Separator());
        menu.Items.Add(close);
        menu.Closed += (_, _) => TrimSoon(5000);
        menu.Opened += (_, _) =>
        {
            _miAutostart.IsChecked = AutostartOn();
            _miTaskbar.IsChecked = OnTaskbar;
            _miClickThrough.IsChecked = _s.ClickThrough;
            _miUseNtp.IsChecked = _s.UseNtpTime;
            _miWeather.IsChecked = _s.ShowWeather;
            _miAlarm.Header = $"Alarm at {ClockFace.TimeText(_s.AlarmHour, _s.AlarmMinute, _face.Hour12)}";
            _miAlarm.IsChecked = _s.AlarmOn;
        };
        return menu;
    }
}
