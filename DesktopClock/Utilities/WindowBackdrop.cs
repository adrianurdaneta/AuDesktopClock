using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopClock;

/// <summary>
/// Applies native Windows 11 Acrylic blur backdrop and rounded corners via DWM/User32 composition APIs.
/// </summary>
public static class WindowBackdrop
{
    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_DISABLED = 0;
    private const int ACCENT_ENABLE_BLURBEHIND = 3;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DEFAULT = 0;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;

    /// <summary>
    /// Converts a WPF color and opacity into the 0xAABBGGRR format expected by <c>ACCENT_ENABLE_ACRYLICBLURBEHIND</c>.
    /// </summary>
    public static uint ToAbgrGradientColor(Color color, double opacity)
    {
        var clampedOpacity = Math.Clamp(opacity, 0d, 1d);
        var alpha = (uint)Math.Clamp((int)Math.Round(clampedOpacity * 255d), 1, 254);
        return (alpha << 24) | ((uint)color.B << 16) | ((uint)color.G << 8) | color.R;
    }

    /// <summary>
    /// Enables or disables native Acrylic blur and corner rounding on <paramref name="window"/>.
    /// </summary>
    public static void ApplyAcrylic(Window window, bool enabled, Color tintColor, double opacity, double cornerRadius, bool dragging = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        try
        {
            var accent = enabled
                ? new AccentPolicy
                {
                    AccentState = dragging ? ACCENT_ENABLE_BLURBEHIND : ACCENT_ENABLE_ACRYLICBLURBEHIND,
                    AccentFlags = 0,
                    GradientColor = ToAbgrGradientColor(tintColor, opacity),
                }
                : new AccentPolicy
                {
                    AccentState = ACCENT_DISABLED,
                    AccentFlags = 0,
                    GradientColor = 0,
                };

            var accentSize = Marshal.SizeOf(accent);
            var accentPtr = Marshal.AllocHGlobal(accentSize);
            try
            {
                Marshal.StructureToPtr(accent, accentPtr, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = WCA_ACCENT_POLICY,
                    Data = accentPtr,
                    SizeOfData = accentSize,
                };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(accentPtr);
            }

            var cornerPreference = enabled
                ? (cornerRadius > 0 ? DWMWCP_ROUND : DWMWCP_DONOTROUND)
                : DWMWCP_DEFAULT;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));
        }
        catch
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
}
