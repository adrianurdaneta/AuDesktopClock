using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace DesktopClock.Tests;

public class VisualEffectsTests
{
    [Theory]
    [InlineData(255, 16, 32, 48, 0.5, 0x80302010u)]
    [InlineData(255, 255, 255, 255, 0.0, 0x01FFFFFFu)] // Clamped to min alpha 1
    [InlineData(255, 0, 0, 0, 1.0, 0xFE000000u)] // Clamped to max alpha 254
    public void ToAbgrGradientColor_EncodesExpectedAbgrAndClampsAlpha(byte a, byte r, byte g, byte b, double opacity, uint expected)
    {
        var color = Color.FromArgb(a, r, g, b);

        var result = WindowBackdrop.ToAbgrGradientColor(color, opacity);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void BackgroundBrushConverter_WithAcrylicEnabled_ReturnsNearTransparentBrush()
    {
        var result = new BackgroundBrushConverter().Convert(
            [true, string.Empty, Colors.Navy, 0.8d, Stretch.Fill, true],
            typeof(Brush),
            null,
            CultureInfo.InvariantCulture);

        var brush = Assert.IsType<SolidColorBrush>(result);
        Assert.Equal(1, brush.Color.A);
    }

    [Fact]
    public void BackgroundBrushConverter_WithAcrylicDisabled_ReturnsOuterColor()
    {
        var result = new BackgroundBrushConverter().Convert(
            [true, string.Empty, Colors.Navy, 0.8d, Stretch.Fill, false],
            typeof(Brush),
            null,
            CultureInfo.InvariantCulture);

        var brush = Assert.IsType<SolidColorBrush>(result);
        Assert.Equal(Colors.Navy, brush.Color);
        Assert.Equal(0.8d, brush.Opacity);
    }

    [Fact]
    public void OutlinedTextBlock_TabularDigits_KeepsConsistentWidthForProportionalFont()
    {
        var (narrowTabular, wideTabular, narrowProportional, wideProportional) = RunOnStaThread(() =>
        {
            var block = new OutlinedTextBlock
            {
                FontFamily = new FontFamily("Georgia"),
                FontSize = 48,
                TabularDigits = true,
            };

            block.Text = "11:11:11";
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var nTab = block.DesiredSize.Width;

            block.Text = "88:88:88";
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var wTab = block.DesiredSize.Width;

            block.TabularDigits = false;
            block.Text = "11:11:11";
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var nProp = block.DesiredSize.Width;

            block.Text = "88:88:88";
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var wProp = block.DesiredSize.Width;

            return (nTab, wTab, nProp, wProp);
        });

        Assert.Equal(narrowTabular, wideTabular);
        Assert.True(wideProportional > narrowProportional);
    }

    [Fact]
    public void ResolveTypeface_ArialNarrowBold_ResolvesBoldCondensedGlyphTypeface()
    {
        var (weight, stretch) = RunOnStaThread(() =>
        {
            var typeface = OutlinedTextBlock.ResolveTypeface(
                new FontFamily("Arial Narrow"),
                FontStyles.Normal,
                FontWeights.Bold,
                FontStretches.Normal);

            Assert.True(typeface.TryGetGlyphTypeface(out var glyph));
            return (glyph.Weight, glyph.Stretch);
        });

        Assert.Equal(FontWeights.Bold, weight);
        Assert.Equal(FontStretches.Condensed, stretch);
    }

    private static T RunOnStaThread<T>(Func<T> action)
    {
        T result = default;
        Exception captured = null;

        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured != null)
            throw new AggregateException(captured);

        return result;
    }
}
