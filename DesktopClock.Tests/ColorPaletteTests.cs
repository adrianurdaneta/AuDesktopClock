using System.Linq;
using System.Windows.Media;

namespace DesktopClock.Tests;

public class ColorPaletteTests
{
    [Theory]
    [InlineData(0, 1, 1, "#FF0000")]
    [InlineData(120, 1, 1, "#00FF00")]
    [InlineData(240, 1, 1, "#0000FF")]
    [InlineData(60, 1, 1, "#FFFF00")]
    [InlineData(0, 0, 1, "#FFFFFF")]
    [InlineData(0, 0, 0, "#000000")]
    [InlineData(360, 1, 1, "#FF0000")] // A full turn is the same hue.
    [InlineData(-120, 1, 1, "#0000FF")]
    public void ToColor_ConvertsHsvToHex(double hue, double saturation, double value, string expected)
    {
        Assert.Equal(expected, Hsv.ToHex(Hsv.ToColor(hue, saturation, value)));
    }

    [Theory]
    [InlineData("#F2B233")]
    [InlineData("#4CC2FF")]
    [InlineData("#1B1B1B")]
    [InlineData("#808080")]
    public void FromColor_ThenToColor_RoundTrips(string hex)
    {
        Assert.True(Hsv.TryParseHex(hex, out var color));
        var hue = 0d;

        Hsv.FromColor(color, ref hue, out var saturation, out var value);

        Assert.Equal(hex, Hsv.ToHex(Hsv.ToColor(hue, saturation, value)));
    }

    [Fact]
    public void FromColor_Grey_KeepsTheHueItWasGiven()
    {
        var hue = 200d;

        Hsv.FromColor(Colors.Gray, ref hue, out var saturation, out _);

        Assert.Equal(200d, hue);
        Assert.Equal(0d, saturation);
    }

    [Theory]
    [InlineData("#F00", "#FF0000")]
    [InlineData("ff8800", "#FF8800")]
    [InlineData("  #1b1b1b ", "#1B1B1B")]
    public void TryParseHex_ReadsCommonForms(string text, string expected)
    {
        Assert.True(Hsv.TryParseHex(text, out var color));
        Assert.Equal(expected, Hsv.ToHex(color));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#GGGGGG")]
    [InlineData("#1234567")]
    public void TryParseHex_RejectsUnreadableText(string text)
    {
        Assert.False(Hsv.TryParseHex(text, out _));
    }

    [Fact]
    public void RecentColors_Add_PutsNewestFirstAndMovesRepeatsUp()
    {
        var recent = RecentColors.Add(["#111111", "#222222"], Colors.Red);
        Assert.Equal(["#FF0000", "#111111", "#222222"], recent);

        recent = RecentColors.Add(recent, Hsv.TryParseHex("#222222", out var grey) ? grey : default);
        Assert.Equal(["#222222", "#FF0000", "#111111"], recent);
    }

    [Fact]
    public void RecentColors_Add_KeepsAtMostFive()
    {
        var recent = Enumerable.Range(1, 5).Select(i => $"#00000{i}").ToList();

        recent = RecentColors.Add(recent, Colors.White);

        Assert.Equal(RecentColors.MaxKept, recent.Count);
        Assert.Equal("#FFFFFF", recent[0]);
        Assert.DoesNotContain("#000005", recent);
    }

    [Fact]
    public void RecentColors_Sanitize_DropsUnreadableAndDuplicateEntries()
    {
        var recent = RecentColors.Sanitize(["#ff0000", "nonsense", null, "#FF0000", "#00ff00"]);

        Assert.Equal(["#FF0000", "#00FF00"], recent);
        Assert.Empty(RecentColors.Sanitize(null));
    }

    [Theory]
    [InlineData(true, true, "#1B1B1B", "#212121", "#FFFFFF")] // Dark background and dark text: switch to light text.
    [InlineData(true, true, "#FFFFFF", "#F3F0E8", "#1A1A1A")] // Light background and light text: switch to dark text.
    public void AutoTextColor_PicksReadableTextOnTheBackground(bool enabled, bool backgroundEnabled, string background, string text, string expected)
    {
        Hsv.TryParseHex(background, out var backgroundColor);
        Hsv.TryParseHex(text, out var textColor);

        var result = ClockTheme.AutoTextColor(enabled, backgroundEnabled, backgroundColor, textColor);

        Assert.NotNull(result);
        Assert.Equal(expected, Hsv.ToHex(result.Value));
    }

    [Fact]
    public void AutoTextColor_DoesNothingWhenOffOrWithoutBackgroundOrAlreadyReadable()
    {
        Assert.Null(ClockTheme.AutoTextColor(false, true, Colors.Black, Colors.Black));
        Assert.Null(ClockTheme.AutoTextColor(true, false, Colors.Black, Colors.Black));

        var readable = ClockTheme.ReadableTextOn(Colors.Black);
        Assert.Null(ClockTheme.AutoTextColor(true, true, Colors.Black, readable));
    }
}
