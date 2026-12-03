using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using FlipClock;

namespace AuDesktopClock.Tests;

public class SettingsAndClockHelpersTests
{
    [Fact]
    public void ResolveTimeZone_NullEmptyOrInvalid_ReturnsLocal()
    {
        Assert.Equal(TimeZoneInfo.Local, ClockWindow.ResolveTimeZone(null));
        Assert.Equal(TimeZoneInfo.Local, ClockWindow.ResolveTimeZone(""));
        Assert.Equal(TimeZoneInfo.Local, ClockWindow.ResolveTimeZone("Invalid/Zone"));
    }

    [Fact]
    public void ResolveTimeZone_ValidUtc_ReturnsUtc()
    {
        Assert.Equal(TimeZoneInfo.Utc, ClockWindow.ResolveTimeZone("UTC"));
    }

    [Fact]
    public void Settings_RoundTripSerialization_PreservesAllFields()
    {
        var original = new Settings
        {
            Scale = 1.25,
            Topmost = false,
            Seconds = true,
            Hour12 = true,
            Compact = true,
            Style = "white",
            SoundMode = "hour",
            AlarmOn = true,
            AlarmHour = 19,
            AlarmMinute = 45,
            UseNtpTime = true,
            NtpServer = "time.google.com",
            ClickThrough = true,
            TimeZoneId = "UTC",
            ShowWeather = true,
            WeatherCity = "Caracas",
            WeatherFahrenheit = true,
            WeatherLatitude = 10.488,
            WeatherLongitude = -66.879,
            WeatherRegion = "Caracas, Distrito Capital, Venezuela",
            RecentWeatherLocations = new List<WeatherLocation>
            {
                new("Caracas", "Distrito Capital", "Venezuela", "VE", 10.488, -66.879),
            },
            ClockOpacity = 0.85,
            CultureName = "es-ES",
            DateFormat = "dd/MM/yyyy",
            DateTextScale = 1.15,
            DateTextColor = "#F2B233",
            AlarmTextScale = 0.9,
            AlarmTextColor = "#EDEAE3",
            WeatherTextScale = 1.1,
            WeatherTextColor = "#64D2FF",
            ShowSecondaryClock = true,
            SecondaryClockLabel = "CCS",
            SecondaryTimeZoneId = "Venezuela Standard Time",
            ShowSecondaryWeather = true,
            SecondaryWeatherCity = "Caracas",
            SecondaryWeatherRegion = "Caracas, Distrito Capital, Venezuela",
            SecondaryWeatherLatitude = 10.488,
            SecondaryWeatherLongitude = -66.879,
        };

        var json = JsonSerializer.Serialize(original);
        var restored = JsonSerializer.Deserialize<Settings>(json);

        Assert.NotNull(restored);
        Assert.Equal(1.25, restored.Scale);
        Assert.False(restored.Topmost);
        Assert.True(restored.Seconds);
        Assert.True(restored.Hour12);
        Assert.True(restored.Compact);
        Assert.Equal("white", restored.Style);
        Assert.Equal("hour", restored.SoundMode);
        Assert.True(restored.AlarmOn);
        Assert.Equal(19, restored.AlarmHour);
        Assert.Equal(45, restored.AlarmMinute);
        Assert.True(restored.UseNtpTime);
        Assert.Equal("time.google.com", restored.NtpServer);
        Assert.True(restored.ClickThrough);
        Assert.Equal("UTC", restored.TimeZoneId);
        Assert.True(restored.ShowWeather);
        Assert.Equal("Caracas", restored.WeatherCity);
        Assert.True(restored.WeatherFahrenheit);
        Assert.Equal(10.488, restored.WeatherLatitude);
        Assert.Equal(-66.879, restored.WeatherLongitude);
        Assert.Equal("Caracas, Distrito Capital, Venezuela", restored.WeatherRegion);
        Assert.Single(restored.RecentWeatherLocations);
        Assert.Equal(0.85, restored.ClockOpacity);
        Assert.Equal("es-ES", restored.CultureName);
        Assert.Equal("dd/MM/yyyy", restored.DateFormat);
        Assert.Equal(1.15, restored.DateTextScale);
        Assert.Equal("#F2B233", restored.DateTextColor);
        Assert.Equal(0.9, restored.AlarmTextScale);
        Assert.Equal("#EDEAE3", restored.AlarmTextColor);
        Assert.Equal(1.1, restored.WeatherTextScale);
        Assert.Equal("#64D2FF", restored.WeatherTextColor);
        Assert.True(restored.ShowSecondaryClock);
        Assert.Equal("CCS", restored.SecondaryClockLabel);
        Assert.Equal("Venezuela Standard Time", restored.SecondaryTimeZoneId);
        Assert.True(restored.ShowSecondaryWeather);
        Assert.Equal("Caracas", restored.SecondaryWeatherCity);
        Assert.Equal("Caracas, Distrito Capital, Venezuela", restored.SecondaryWeatherRegion);
        Assert.Equal(10.488, restored.SecondaryWeatherLatitude);
        Assert.Equal(-66.879, restored.SecondaryWeatherLongitude);
    }

    [Theory]
    [InlineData(true, true, true, 0)]
    [InlineData(false, false, false, 0)]
    [InlineData(false, true, false, 48)]
    [InlineData(false, false, true, 38)]
    [InlineData(false, true, true, 84)]
    public void ClockFace_ComputeFooterHeight_MatchesExpectedLayout(bool compact, bool showWeather, bool showSecondary, double expected)
    {
        Assert.Equal(expected, ClockFace.ComputeFooterHeight(compact, showWeather, showSecondary));
    }

    [Fact]
    public void ClockFace_ResolveCultureAndFormatHeaderDate_WorkAcrossLocalesAndPatterns()
    {
        var es = ClockFace.ResolveCulture("es-ES");
        var en = ClockFace.ResolveCulture("en-US");
        var dt = new DateTime(2026, 12, 2);

        var (esDay, esDate) = ClockFace.FormatHeaderDate(dt, es, null);
        Assert.Equal("MIÉRCOLES", esDay);
        Assert.Contains("02", esDate);

        var (enDay, _) = ClockFace.FormatHeaderDate(dt, en, null);
        Assert.Equal("WEDNESDAY", enDay);

        var (custom, secondary) = ClockFace.FormatHeaderDate(dt, es, "yyyy-MM-dd");
        Assert.Equal("2026-12-02", custom);
        Assert.Equal("", secondary);

        // Invalid pattern falls back cleanly instead of throwing
        var (fallbackDay, _) = ClockFace.FormatHeaderDate(dt, en, "%");
        Assert.Equal("WEDNESDAY", fallbackDay);
    }

    [Fact]
    public void AppXaml_DefinesExpectedPanelResourceKeys_AndWeatherWindowDoesNotUseHexField()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var appXamlPath = Path.Combine(repoRoot, "AuDesktopClock", "App.xaml");
        var weatherWindowPath = Path.Combine(repoRoot, "AuDesktopClock", "WeatherWindow.cs");

        var doc = XDocument.Load(appXamlPath);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var keys = doc.Descendants()
            .Select(e => e.Attribute(x + "Key")?.Value)
            .Where(v => v != null)
            .ToHashSet();

        Assert.Contains("PanelTextBox", keys);
        Assert.Contains("PanelButton", keys);
        Assert.Contains("PanelButtonPrimary", keys);
        Assert.Contains("PanelButtonQuiet", keys);

        var weatherSource = File.ReadAllText(weatherWindowPath);
        Assert.DoesNotContain("HexField", weatherSource);
    }
}
