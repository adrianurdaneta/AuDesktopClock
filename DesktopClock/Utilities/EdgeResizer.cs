using System;
using System.Windows;
using System.Windows.Input;

namespace DesktopClock;

public enum ResizeEdge
{
    None,
    Left,
    Right,
    Top,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// Hit-tests window edges/corners and maps drag deltas to proportional clock height changes.
/// </summary>
public static class EdgeResizer
{
    public static ResizeEdge HitTestEdge(Point position, Size windowSize, double gripSize = 6)
    {
        if (windowSize.Width < gripSize * 3 || windowSize.Height < gripSize * 2)
            return ResizeEdge.None;

        var left = position.X <= gripSize;
        var right = position.X >= windowSize.Width - gripSize;
        var top = position.Y <= gripSize;
        var bottom = position.Y >= windowSize.Height - gripSize;

        if (top && left)
            return ResizeEdge.TopLeft;
        if (top && right)
            return ResizeEdge.TopRight;
        if (bottom && left)
            return ResizeEdge.BottomLeft;
        if (bottom && right)
            return ResizeEdge.BottomRight;
        if (left)
            return ResizeEdge.Left;
        if (right)
            return ResizeEdge.Right;
        if (top)
            return ResizeEdge.Top;
        if (bottom)
            return ResizeEdge.Bottom;

        return ResizeEdge.None;
    }

    public static Cursor GetCursor(ResizeEdge edge) => edge switch
    {
        ResizeEdge.Left or ResizeEdge.Right => Cursors.SizeWE,
        ResizeEdge.Top or ResizeEdge.Bottom => Cursors.SizeNS,
        ResizeEdge.TopLeft or ResizeEdge.BottomRight => Cursors.SizeNWSE,
        ResizeEdge.TopRight or ResizeEdge.BottomLeft => Cursors.SizeNESW,
        _ => null,
    };

    public static int ComputeResizedHeight(
        int startHeight,
        ResizeEdge edge,
        Vector screenDelta,
        double startWidth,
        int minHeight = 16,
        int maxHeight = 512)
    {
        var aspectScale = startHeight / Math.Max(1d, startWidth);

        var heightDelta = edge switch
        {
            ResizeEdge.Top => -screenDelta.Y,
            ResizeEdge.Bottom => screenDelta.Y,
            ResizeEdge.Left => -screenDelta.X * aspectScale,
            ResizeEdge.Right => screenDelta.X * aspectScale,
            ResizeEdge.TopLeft => ((-screenDelta.X * aspectScale) + (-screenDelta.Y)) / 2,
            ResizeEdge.TopRight => ((screenDelta.X * aspectScale) + (-screenDelta.Y)) / 2,
            ResizeEdge.BottomLeft => ((-screenDelta.X * aspectScale) + screenDelta.Y) / 2,
            ResizeEdge.BottomRight => ((screenDelta.X * aspectScale) + screenDelta.Y) / 2,
            _ => 0d,
        };

        return Math.Clamp((int)Math.Round(startHeight + heightDelta), minHeight, maxHeight);
    }
}
