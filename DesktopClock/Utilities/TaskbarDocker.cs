using System;
using System.Windows;
using System.Windows.Media;

namespace DesktopClock;

/// <summary>
/// Computes compact sizing and placement for docking the clock over the Windows taskbar.
/// </summary>
public static class TaskbarDocker
{
    public static int ComputeCompactHeight(double taskbarHeight) =>
        Math.Clamp((int)Math.Round(taskbarHeight * 0.62), 18, 36);

    public static Rect ComputeTaskbarClockRect(Rect taskbarRect, Size clockSize, double margin = 6)
    {
        var left = Math.Max(taskbarRect.Left + margin, taskbarRect.Right - clockSize.Width - margin);
        var top = taskbarRect.Top + ((taskbarRect.Height - clockSize.Height) / 2);
        return new Rect(left, top, clockSize.Width, clockSize.Height);
    }

    public static bool TryGetTaskbarRect(Window window, out Rect taskbarRect)
    {
        taskbarRect = default;
        var bar = NativeMethods.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
        if (bar == IntPtr.Zero || !NativeMethods.IsWindowVisible(bar) || !NativeMethods.GetWindowRect(bar, out var rect))
            return false;

        var dpi = VisualTreeHelper.GetDpi(window);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1d;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1d;

        taskbarRect = new Rect(
            rect.Left / scaleX,
            rect.Top / scaleY,
            (rect.Right - rect.Left) / scaleX,
            (rect.Bottom - rect.Top) / scaleY);
        return true;
    }
}
