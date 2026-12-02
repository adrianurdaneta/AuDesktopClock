using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace DesktopClock;

/// <summary>
/// Colors as hue (0-360), saturation and brightness (0-1), and as "#RRGGBB" text, for the color picker.
/// </summary>
public static class Hsv
{
    public static Color ToColor(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);

        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs((hue / 60 % 2) - 1));
        var m = value - chroma;

        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };

        return Color.FromRgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>
    /// Splits a color into hue, saturation and brightness. A grey has no hue of its own, so <paramref name="hue"/> is left as it was.
    /// </summary>
    public static void FromColor(Color color, ref double hue, out double saturation, out double value)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        value = max;
        saturation = max <= 0 ? 0 : delta / max;
        if (delta <= 0)
            return;

        var sector = max == r ? ((g - b) / delta % 6) : max == g ? ((b - r) / delta) + 2 : ((r - g) / delta) + 4;
        hue = ((sector * 60) + 360) % 360;
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>
    /// Reads "#RRGGBB", "RRGGBB" or the short "#RGB" as an opaque color.
    /// </summary>
    public static bool TryParseHex(string text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var digits = text.Trim().TrimStart('#');
        if (digits.Length == 3)
            digits = $"{digits[0]}{digits[0]}{digits[1]}{digits[1]}{digits[2]}{digits[2]}";

        if (digits.Length != 6 || !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            return false;

        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}

/// <summary>
/// The last colors picked, newest first, kept as "#RRGGBB" text in the settings.
/// </summary>
public static class RecentColors
{
    public const int MaxKept = 5;

    /// <summary>
    /// Puts <paramref name="color"/> first, drops an earlier copy of it and anything unreadable, and keeps at most <see cref="MaxKept"/>.
    /// </summary>
    public static List<string> Add(IEnumerable<string> recent, Color color)
    {
        var hex = Hsv.ToHex(color);
        return Sanitize(new[] { hex }.Concat(recent ?? []));
    }

    /// <summary>
    /// Keeps only readable colors, once each in their first position, up to <see cref="MaxKept"/>.
    /// </summary>
    public static List<string> Sanitize(IEnumerable<string> recent) =>
        (recent ?? [])
            .Select(text => Hsv.TryParseHex(text, out var color) ? Hsv.ToHex(color) : null)
            .Where(hex => hex != null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxKept)
            .ToList();

    public static List<Color> ToColors(IEnumerable<string> recent) =>
        Sanitize(recent).Select(hex => Hsv.TryParseHex(hex, out var color) ? color : default).ToList();
}
