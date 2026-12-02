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
