using System;
using System.Globalization;
using System.Windows.Media;

namespace DesktopClock;

public readonly record struct FlipClockDisplay(
    string Hours,
    string Minutes,
    string Seconds,
    string Meridiem,
    string DateText);

public readonly record struct FlipTilePalette(
    Color TopStart,
    Color TopEnd,
    Color BottomStart,
    Color BottomEnd,
    Color BorderColor,
    Color HingeColor);

/// <summary>
/// Pure formatting and palette helpers for the animated split-flap (Sense Flip Clock) view.
/// </summary>
public static class FlipClockState
{
    public static FlipClockDisplay FromDateTime(
        DateTimeOffset now,
        TimeZoneInfo zone,
        bool use12Hour,
        bool showSeconds,
        bool showDate,
        CultureInfo culture)
    {
        culture ??= CultureInfo.CurrentCulture;
        var local = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local);

        string hours;
        string meridiem;
        if (use12Hour)
        {
            var h = local.Hour % 12;
            if (h == 0)
                h = 12;
            hours = h.ToString("00", CultureInfo.InvariantCulture);
            meridiem = local.ToString("tt", culture);
        }
        else
        {
            hours = local.Hour.ToString("00", CultureInfo.InvariantCulture);
            meridiem = string.Empty;
        }

        var minutes = local.Minute.ToString("00", CultureInfo.InvariantCulture);
        var seconds = showSeconds ? local.Second.ToString("00", CultureInfo.InvariantCulture) : string.Empty;
        var dateText = showDate ? local.ToString("ddd, MMM dd", culture) : string.Empty;

        return new FlipClockDisplay(hours, minutes, seconds, meridiem, dateText);
    }

    public static FlipTilePalette DeriveTilePalette(Color baseColor)
    {
        var luminance = ((0.2126 * baseColor.R) + (0.7152 * baseColor.G) + (0.0722 * baseColor.B)) / 255d;

        if (luminance >= 0.45)
        {
            // Light Sense-style silver-white card.
            return new FlipTilePalette(
                TopStart: Mix(baseColor, Colors.White, 0.35),
                TopEnd: Mix(baseColor, Colors.Black, 0.04),
                BottomStart: baseColor,
                BottomEnd: Mix(baseColor, Colors.Black, 0.08),
                BorderColor: Mix(baseColor, Colors.Black, 0.22),
                HingeColor: Color.FromArgb(0x55, 0x00, 0x00, 0x00));
        }

        // Dark charcoal card.
        return new FlipTilePalette(
            TopStart: Mix(baseColor, Colors.White, 0.08),
            TopEnd: Mix(baseColor, Colors.Black, 0.10),
            BottomStart: baseColor,
            BottomEnd: Mix(baseColor, Colors.Black, 0.28),
            BorderColor: Mix(baseColor, Colors.White, 0.14),
            HingeColor: Color.FromArgb(0x88, 0x00, 0x00, 0x00));
    }

    private static Color Mix(Color a, Color b, double share) => Color.FromRgb(
        (byte)Math.Round(a.R + ((b.R - a.R) * share)),
        (byte)Math.Round(a.G + ((b.G - a.G) * share)),
        (byte)Math.Round(a.B + ((b.B - a.B) * share)));
}
