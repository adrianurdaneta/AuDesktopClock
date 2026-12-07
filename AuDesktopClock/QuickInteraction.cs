using System.Windows;

namespace FlipClock;

public enum SnapPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
    Center,
}

public static class ClockSnapHelper
{
    public static (double Left, double Top) ComputeSnapPoint(
        SnapPosition position,
        Rect workArea,
        double width,
        double height,
        double margin = 12)
    {
        double leftX = workArea.Left + margin;
        double centerX = workArea.Left + (workArea.Width - width) / 2.0;
        double rightX = workArea.Right - width - margin;

        double topY = workArea.Top + margin;
        double centerY = workArea.Top + (workArea.Height - height) / 2.0;
        double bottomY = workArea.Bottom - height - margin;

        return position switch
        {
            SnapPosition.TopLeft => (leftX, topY),
            SnapPosition.TopCenter => (centerX, topY),
            SnapPosition.TopRight => (rightX, topY),
            SnapPosition.BottomLeft => (leftX, bottomY),
            SnapPosition.BottomCenter => (centerX, bottomY),
            SnapPosition.BottomRight => (rightX, bottomY),
            SnapPosition.Center => (centerX, centerY),
            _ => (rightX, topY),
        };
    }
}

public static class GlobalHotkeys
{
    public const string DefaultToggleVisible = "Ctrl+Alt+Shift+H";
    public const string DefaultToggleClickThrough = "Ctrl+Alt+Shift+C";
    public const string DefaultOpenSettings = "Ctrl+Alt+Shift+S";

    public static bool TryParse(string? gesture, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;

        if (string.IsNullOrWhiteSpace(gesture))
            return false;

        string? keyToken = null;
        foreach (var raw in gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL":
                    modifiers |= Native.MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= Native.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= Native.MOD_SHIFT;
                    break;
                case "WIN" or "WINDOWS":
                    modifiers |= Native.MOD_WIN;
                    break;
                default:
                    if (keyToken != null) return false;
                    keyToken = raw.ToUpperInvariant();
                    break;
            }
        }

        if (modifiers == 0 || keyToken == null)
            return false;

        if (keyToken.Length == 1)
        {
            char ch = keyToken[0];
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = ch;
                return true;
            }
            return false;
        }

        if (keyToken.StartsWith('F') && int.TryParse(keyToken[1..], out int fn) && fn is >= 1 and <= 12)
        {
            vk = (uint)(0x70 + (fn - 1));
            return true;
        }

        return false;
    }

    public static string Normalize(string? gesture, string fallback)
    {
        if (!TryParse(gesture, out uint mods, out uint vk))
            return fallback;

        var parts = new List<string>(5);
        if ((mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((mods & Native.MOD_ALT) != 0) parts.Add("Alt");
        if ((mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((mods & Native.MOD_WIN) != 0) parts.Add("Win");

        string keyName = vk is >= 0x70 and <= 0x7B
            ? $"F{vk - 0x70 + 1}"
            : ((char)vk).ToString();
        parts.Add(keyName);
        return string.Join("+", parts);
    }
}
