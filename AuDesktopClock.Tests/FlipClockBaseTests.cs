using System.Windows.Media;
using FlipClock;

namespace AuDesktopClock.Tests;

public class FlipClockBaseTests
{
    [Theory]
    [InlineData(0, 1, 1, "#FF0000")]
    [InlineData(120, 1, 1, "#00FF00")]
    [InlineData(240, 1, 1, "#0000FF")]
    [InlineData(0, 0, 1, "#FFFFFF")]
    [InlineData(0, 0, 0, "#000000")]
    public void Hsv_ToColor_ProducesExpectedHex(double h, double s, double v, string expected)
    {
        Assert.Equal(expected, Hsv.Hex(Hsv.ToColor(h, s, v)));
    }

    [Theory]
    [InlineData("#F00", "#FF0000")]
    [InlineData("f2b233", "#F2B233")]
    [InlineData(" #1b1b1d ", "#1B1B1D")]
    public void Hsv_TryHex_ParsesValidFormats(string input, string expected)
    {
        Assert.True(Hsv.TryHex(input, out var color));
        Assert.Equal(expected, Hsv.Hex(color));
    }

    [Fact]
    public void Theme_InkOn_PicksHighContrastInk()
    {
        var onWhite = Theme.InkOn(Colors.White);
        var onBlack = Theme.InkOn(Colors.Black);

        Assert.True(Theme.Luminance(onWhite) < 0.2);
        Assert.True(Theme.Luminance(onBlack) > 0.7);
    }

    [Theory]
    [InlineData(0, 5, false, "00:05")]
    [InlineData(0, 5, true, "12:05 AM")]
    [InlineData(12, 7, true, "12:07 PM")]
    [InlineData(19, 45, true, "7:45 PM")]
    [InlineData(19, 45, false, "19:45")]
    public void ClockFace_TimeText_Formats24hAnd12h(int hour, int minute, bool hour12, string expected)
    {
        Assert.Equal(expected, ClockFace.TimeText(hour, minute, hour12));
    }
}
