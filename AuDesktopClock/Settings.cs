using System.IO;
using System.Text.Json;

namespace FlipClock;

/// <summary>What the widget remembers between starts. Stored in %APPDATA%\FlipClock\settings.json.</summary>
internal sealed class Settings
{
    public const double DefaultScale = 0.75;

    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Scale { get; set; } = DefaultScale;
    public bool Topmost { get; set; } = true;
    public bool Seconds { get; set; }

    /// <summary>Cards only (no date line, bell, pin): chosen automatically when the clock is made very small.</summary>
    public bool Compact { get; set; }
    public bool Sound { get; set; } = true;

    /// <summary>Where and how big the clock was before "Put on the taskbar", so that it can go back there.</summary>
    public double? BackLeft { get; set; }
    public double? BackTop { get; set; }
    public double? BackScale { get; set; }
    public bool? BackCompact { get; set; }

    /// <summary>"flip" (every card), "hour" (only at the full hour) or "off". Missing in files from before 1.2.</summary>
    public string? SoundMode { get; set; }

    public bool AlarmOn { get; set; }
    public int AlarmHour { get; set; } = 7;
    public int AlarmMinute { get; set; }

    /// <summary>"black" or "white".</summary>
    public string Style { get; set; } = "black";

    /// <summary>12-hour clock with an AM/PM card. Off = 24-hour clock.</summary>
    public bool Hour12 { get; set; }

    /// <summary>
    /// Colours chosen for the digits, the flaps and the frame, as "#RRGGBB": one set for the black clock,
    /// one for the white clock. Missing = the colour that belongs to the look.
    /// </summary>
    public string? DigitColor { get; set; }
    public string? DigitColorWhite { get; set; }
    public string? FlapColor { get; set; }
    public string? FlapColorWhite { get; set; }
    public string? FrameColor { get; set; }
    public string? FrameColorWhite { get; set; }

    /// <summary>The last colours chosen, newest first, at most five.</summary>
    public List<string> RecentColors { get; set; } = new();
    public const int RecentColorsKept = 5;

    public bool UseNtpTime { get; set; }
    public string NtpServer { get; set; } = NtpTimeService.DefaultServer;
    public bool ClickThrough { get; set; }
    public string? TimeZoneId { get; set; }

    public bool ShowWeather { get; set; }
    public string WeatherCity { get; set; } = "Madrid";
    public bool WeatherFahrenheit { get; set; }
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }
    public string? WeatherRegion { get; set; }
    public List<WeatherLocation> RecentWeatherLocations { get; set; } = new();
    public const int RecentWeatherLocationsKept = 5;

    public double ClockOpacity { get; set; } = 1.0;
    public string? CultureName { get; set; }
    public string? DateFormat { get; set; }

    public double DateTextScale { get; set; } = 1.0;
    public string? DateTextColor { get; set; }
    public double AlarmTextScale { get; set; } = 1.0;
    public string? AlarmTextColor { get; set; }
    public double WeatherTextScale { get; set; } = 1.0;
    public string? WeatherTextColor { get; set; }

    public bool ShowSecondaryClock { get; set; }
    public string SecondaryClockLabel { get; set; } = "UTC";
    public string? SecondaryTimeZoneId { get; set; } = "UTC";
    public bool ShowSecondaryWeather { get; set; }
    public string SecondaryWeatherCity { get; set; } = "London";
    public string? SecondaryWeatherRegion { get; set; }
    public double? SecondaryWeatherLatitude { get; set; }
    public double? SecondaryWeatherLongitude { get; set; }

    public bool GlobalHotkeysEnabled { get; set; } = true;
    public string HotkeyToggleVisible { get; set; } = GlobalHotkeys.DefaultToggleVisible;
    public string HotkeyToggleClickThrough { get; set; } = GlobalHotkeys.DefaultToggleClickThrough;
    public string HotkeyOpenSettings { get; set; } = GlobalHotkeys.DefaultOpenSettings;
    public bool HoverPeekEnabled { get; set; }
    public double HoverPeekOpacity { get; set; } = 0.18;
    public double? LastFreeLeft { get; set; }
    public double? LastFreeTop { get; set; }

    internal static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AuDesktopClock", "settings.json");

    internal static string FolderPath => Path.GetDirectoryName(FilePath)!;

    /// <summary>How long a deferred save waits for the next change before it writes.</summary>
    internal static TimeSpan SaveDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    private static readonly JsonSerializerOptions SaveOptions = new() { WriteIndented = true };

    private readonly object _saveGate = new();
    private Timer? _saveTimer;
    private string? _pendingJson;

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
                if (s != null)
                {
                    if (double.IsNaN(s.Scale) || s.Scale < 0.2 || s.Scale > 6) s.Scale = DefaultScale;
                    s.SoundMode ??= s.Sound ? "flip" : "off"; // settings from 1.1 only had on/off
                    s.AlarmHour = Math.Clamp(s.AlarmHour, 0, 23);
                    s.AlarmMinute = Math.Clamp(s.AlarmMinute, 0, 59);
                    s.RecentColors ??= new();
                    s.RecentColors.RemoveAll(c => !Hsv.TryHex(c, out _));
                    if (s.RecentColors.Count > RecentColorsKept)
                        s.RecentColors.RemoveRange(RecentColorsKept, s.RecentColors.Count - RecentColorsKept);
                    s.ClockOpacity = double.IsNaN(s.ClockOpacity) ? 1.0 : Math.Clamp(s.ClockOpacity, 0.25, 1.0);
                    s.RecentWeatherLocations ??= new();
                    if (s.RecentWeatherLocations.Count > RecentWeatherLocationsKept)
                        s.RecentWeatherLocations.RemoveRange(RecentWeatherLocationsKept, s.RecentWeatherLocations.Count - RecentWeatherLocationsKept);
                    s.DateTextScale = double.IsNaN(s.DateTextScale) ? 1.0 : Math.Clamp(s.DateTextScale, 0.75, 1.4);
                    s.AlarmTextScale = double.IsNaN(s.AlarmTextScale) ? 1.0 : Math.Clamp(s.AlarmTextScale, 0.75, 1.4);
                    s.WeatherTextScale = double.IsNaN(s.WeatherTextScale) ? 1.0 : Math.Clamp(s.WeatherTextScale, 0.75, 1.4);
                    if (!Hsv.TryHex(s.DateTextColor, out _)) s.DateTextColor = null;
                    if (!Hsv.TryHex(s.AlarmTextColor, out _)) s.AlarmTextColor = null;
                    if (!Hsv.TryHex(s.WeatherTextColor, out _)) s.WeatherTextColor = null;
                    if (string.IsNullOrWhiteSpace(s.SecondaryClockLabel)) s.SecondaryClockLabel = "UTC";
                    s.HoverPeekOpacity = double.IsNaN(s.HoverPeekOpacity) ? 0.18 : Math.Clamp(s.HoverPeekOpacity, 0.10, 0.60);
                    s.HotkeyToggleVisible = GlobalHotkeys.Normalize(s.HotkeyToggleVisible, GlobalHotkeys.DefaultToggleVisible);
                    s.HotkeyToggleClickThrough = GlobalHotkeys.Normalize(s.HotkeyToggleClickThrough, GlobalHotkeys.DefaultToggleClickThrough);
                    s.HotkeyOpenSettings = GlobalHotkeys.Normalize(s.HotkeyOpenSettings, GlobalHotkeys.DefaultOpenSettings);
                    return s;
                }
            }
        }
        catch { /* unreadable file: start with defaults */ }
        return new Settings();
    }

    /// <summary>
    /// Write the file now. The file is built beside the real one and then moved onto it, so a crash or a power
    /// cut in the middle of a save cannot leave a half-written settings file behind (which would read back as
    /// the defaults and silently throw the user's configuration away).
    /// </summary>
    public void Save()
    {
        var json = JsonSerializer.Serialize(this, SaveOptions);

        lock (_saveGate)
        {
            _pendingJson = null; // this snapshot is newer than anything waiting
            WriteJson(json);
        }
    }

    /// <summary>
    /// Ask for a save in a moment. Values that change on every tick of a slider call this instead of
    /// <see cref="Save"/>, so a drag ends up writing the file once instead of once per pixel.
    /// </summary>
    public void SaveSoon()
    {
        // Serialize here, on the caller's thread: the timer must never walk the object graph while the
        // window is changing it.
        var json = JsonSerializer.Serialize(this, SaveOptions);

        lock (_saveGate)
        {
            _pendingJson = json;
            _saveTimer ??= new Timer(_ => WritePending(), null, Timeout.Infinite, Timeout.Infinite);
            _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Write a deferred save right now, if there is one.</summary>
    public void Flush()
    {
        lock (_saveGate)
        {
            _saveTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            WritePendingLocked();
        }
    }

    private void WritePending()
    {
        lock (_saveGate)
            WritePendingLocked();
    }

    private void WritePendingLocked()
    {
        var json = _pendingJson;
        _pendingJson = null;
        if (json != null)
            WriteJson(json);
    }

    private static void WriteJson(string json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch
        {
            // not being able to save must never crash the clock
        }
    }
}
