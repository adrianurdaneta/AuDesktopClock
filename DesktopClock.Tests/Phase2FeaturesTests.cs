using System;
using System.Windows;
using System.Windows.Input;

namespace DesktopClock.Tests;

public class Phase2FeaturesTests
{
    [Fact]
    public void DailyAlarm_TriggersOnceAtTargetMinuteAndAutoStopsAfter60Seconds()
    {
        var alarm = new DailyAlarm();
        var start = new DateTimeOffset(2026, 12, 2, 7, 30, 0, TimeSpan.Zero);

        // Before target time -> Idle.
        Assert.Equal(AlarmTickState.Idle, alarm.Tick(start.AddMinutes(-1), TimeZoneInfo.Utc, true, 7, 30));
        Assert.False(alarm.IsRinging);

        // Exact minute -> Started.
        Assert.Equal(AlarmTickState.Started, alarm.Tick(start, TimeZoneInfo.Utc, true, 7, 30));
        Assert.True(alarm.IsRinging);
        Assert.True(alarm.FlashOn);

        // Subsequent ticks toggle FlashOn until 60 seconds.
        for (var i = 1; i < DailyAlarm.AutoStopSeconds; i++)
        {
            var expectedFlash = i % 2 == 0;
            Assert.Equal(AlarmTickState.Ringing, alarm.Tick(start.AddSeconds(i), TimeZoneInfo.Utc, true, 7, 30));
            Assert.Equal(expectedFlash, alarm.FlashOn);
        }

        // Tick 60 -> auto-stops.
        Assert.Equal(AlarmTickState.Stopped, alarm.Tick(start.AddSeconds(DailyAlarm.AutoStopSeconds), TimeZoneInfo.Utc, true, 7, 30));
        Assert.False(alarm.IsRinging);
        Assert.False(alarm.FlashOn);
    }

    [Fact]
    public void DailyAlarm_SilenceDoesNotRetriggerInSameMinute()
    {
        var alarm = new DailyAlarm();
        var start = new DateTimeOffset(2026, 12, 2, 7, 30, 0, TimeSpan.Zero);

        Assert.Equal(AlarmTickState.Started, alarm.Tick(start, TimeZoneInfo.Utc, true, 7, 30));
        alarm.Silence();
        Assert.False(alarm.IsRinging);

        Assert.Equal(AlarmTickState.Idle, alarm.Tick(start.AddSeconds(15), TimeZoneInfo.Utc, true, 7, 30));
        Assert.False(alarm.IsRinging);
    }

    [Fact]
    public void DailyAlarm_DisablingWhileRingingStopsImmediately()
    {
        var alarm = new DailyAlarm();
        var start = new DateTimeOffset(2026, 12, 2, 7, 30, 0, TimeSpan.Zero);

        Assert.Equal(AlarmTickState.Started, alarm.Tick(start, TimeZoneInfo.Utc, true, 7, 30));
        Assert.Equal(AlarmTickState.Stopped, alarm.Tick(start.AddSeconds(1), TimeZoneInfo.Utc, false, 7, 30));
        Assert.False(alarm.IsRinging);
    }

    [Theory]
    [InlineData(20, 18)]
    [InlineData(48, 30)]
    [InlineData(80, 36)]
    public void TaskbarDocker_ComputeCompactHeight_ClampsCorrectly(double taskbarHeight, int expected)
    {
        Assert.Equal(expected, TaskbarDocker.ComputeCompactHeight(taskbarHeight));
    }

    [Fact]
    public void TaskbarDocker_ComputeTaskbarClockRect_PlacesAtRightAndCenteredVertically()
    {
        var taskbar = new Rect(0, 1032, 1920, 48);
        var clock = new Size(110, 30);

        var result = TaskbarDocker.ComputeTaskbarClockRect(taskbar, clock, margin: 6);

        Assert.Equal(1804, result.Left);
        Assert.Equal(1041, result.Top);
        Assert.Equal(110, result.Width);
        Assert.Equal(30, result.Height);
    }

    [Theory]
    [InlineData(2, 2, ResizeEdge.TopLeft)]
    [InlineData(198, 2, ResizeEdge.TopRight)]
    [InlineData(2, 46, ResizeEdge.BottomLeft)]
    [InlineData(198, 46, ResizeEdge.BottomRight)]
    [InlineData(2, 24, ResizeEdge.Left)]
    [InlineData(198, 24, ResizeEdge.Right)]
    [InlineData(100, 2, ResizeEdge.Top)]
    [InlineData(100, 46, ResizeEdge.Bottom)]
    [InlineData(100, 24, ResizeEdge.None)]
    public void EdgeResizer_HitTestEdge_DetectsEdgesCornersAndInterior(double x, double y, ResizeEdge expected)
    {
        var edge = EdgeResizer.HitTestEdge(new Point(x, y), new Size(200, 48));
        Assert.Equal(expected, edge);
    }

    [Fact]
    public void EdgeResizer_HitTestEdge_IgnoresTinyWindows()
    {
        Assert.Equal(ResizeEdge.None, EdgeResizer.HitTestEdge(new Point(1, 1), new Size(15, 10)));
    }

    [Theory]
    [InlineData(48, ResizeEdge.Bottom, 20, 0, 200, 68)]
    [InlineData(48, ResizeEdge.Top, -20, 0, 200, 68)]
    [InlineData(48, ResizeEdge.Bottom, -100, 0, 200, 16)] // Min clamp
    [InlineData(48, ResizeEdge.Bottom, 1000, 0, 200, 512)] // Max clamp
    [InlineData(48, ResizeEdge.Right, 0, 50, 200, 60)] // +50px width * (48/200) = +12px height
    public void EdgeResizer_ComputeResizedHeight_ScalesAndClamps(int startHeight, ResizeEdge edge, double dy, double dx, double startWidth, int expected)
    {
        var height = EdgeResizer.ComputeResizedHeight(startHeight, edge, new Vector(dx, dy), startWidth);
        Assert.Equal(expected, height);
    }

    [Fact]
    public void EdgeResizer_GetCursor_ReturnsExpectedCursors()
    {
        Assert.Equal(Cursors.SizeWE, EdgeResizer.GetCursor(ResizeEdge.Left));
        Assert.Equal(Cursors.SizeNS, EdgeResizer.GetCursor(ResizeEdge.Top));
        Assert.Equal(Cursors.SizeNWSE, EdgeResizer.GetCursor(ResizeEdge.BottomRight));
        Assert.Equal(Cursors.SizeNESW, EdgeResizer.GetCursor(ResizeEdge.TopRight));
        Assert.Null(EdgeResizer.GetCursor(ResizeEdge.None));
    }
}
