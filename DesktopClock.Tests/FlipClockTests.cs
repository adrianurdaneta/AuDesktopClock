using System;
using System.Globalization;
using System.Windows.Media;

namespace DesktopClock.Tests;

public class FlipClockTests
{
    [Theory]
    [InlineData(0, 5, false, "00", "05", "")]
    [InlineData(0, 5, true, "12", "05", "AM")]
    [InlineData(12, 7, true, "12", "07", "PM")]
    [InlineData(19, 45, true, "07", "45", "PM")]
    [InlineData(19, 45, false, "19", "45", "")]
    public void FromDateTime_FormatsHoursMinutesAndMeridiemCorrectly(
        int hour, int minute, bool use12Hour, string expectedHours, string expectedMinutes, string expectedMeridiem)
    {
        var now = new DateTimeOffset(2026, 12, 2, hour, minute, 33, TimeSpan.Zero);

        var display = FlipClockState.FromDateTime(now, TimeZoneInfo.Utc, use12Hour, showSeconds: false, showDate: false, CultureInfo.InvariantCulture);

        Assert.Equal(expectedHours, display.Hours);
        Assert.Equal(expectedMinutes, display.Minutes);
        Assert.Equal(expectedMeridiem, display.Meridiem);
        Assert.Equal(string.Empty, display.Seconds);
        Assert.Equal(string.Empty, display.DateText);
    }

    [Fact]
    public void FromDateTime_IncludesSecondsAndDateWhenEnabled()
    {
        var now = new DateTimeOffset(2026, 12, 2, 14, 9, 8, TimeSpan.Zero);

        var display = FlipClockState.FromDateTime(now, TimeZoneInfo.Utc, use12Hour: false, showSeconds: true, showDate: true, CultureInfo.InvariantCulture);

        Assert.Equal("14", display.Hours);
        Assert.Equal("09", display.Minutes);
        Assert.Equal("08", display.Seconds);
        Assert.NotEmpty(display.DateText);
    }

    [Fact]
    public void FromDateTime_AppliesTargetTimeZone()
    {
        var utc = new DateTimeOffset(2026, 12, 2, 23, 30, 0, TimeSpan.Zero);
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("UTC+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2");

        var display = FlipClockState.FromDateTime(utc, plusTwo, use12Hour: false, showSeconds: false, showDate: false, CultureInfo.InvariantCulture);

        Assert.Equal("01", display.Hours);
        Assert.Equal("30", display.Minutes);
    }

    [Fact]
    public void DeriveTilePalette_ProducesDistinctLightAndDarkPalettes()
    {
        var light = FlipClockState.DeriveTilePalette(Color.FromRgb(0xF0, 0xF0, 0xF0));
        var dark = FlipClockState.DeriveTilePalette(Color.FromRgb(0x1B, 0x1B, 0x1B));

        Assert.True(light.TopStart.R > dark.TopStart.R);
        Assert.True(light.BottomEnd.G > dark.BottomEnd.G);
        Assert.NotEqual(light.BorderColor, dark.BorderColor);
    }
}
