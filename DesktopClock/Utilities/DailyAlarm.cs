using System;

namespace DesktopClock;

/// <summary>
/// State returned by <see cref="DailyAlarm.Tick"/> on each second.
/// </summary>
public enum AlarmTickState
{
    Idle,
    Started,
    Ringing,
    Stopped,
}

/// <summary>
/// Tracks a daily alarm (hour and minute), toggling a visual flash while ringing
/// and automatically stopping after <see cref="AutoStopSeconds"/> seconds.
/// </summary>
public sealed class DailyAlarm
{
    public const int AutoStopSeconds = 60;

    private DateTime? _lastTriggeredMinute;
    private int _ringingSeconds;

    public bool IsRinging { get; private set; }
    public bool FlashOn { get; private set; }

    public AlarmTickState Tick(DateTimeOffset now, TimeZoneInfo zone, bool enabled, int hour, int minute)
    {
        hour = Math.Clamp(hour, 0, 23);
        minute = Math.Clamp(minute, 0, 59);

        var local = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local);
        var minuteKey = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0);

        if (!enabled)
        {
            if (IsRinging)
            {
                Silence();
                return AlarmTickState.Stopped;
            }

            return AlarmTickState.Idle;
        }

        if (!IsRinging && local.Hour == hour && local.Minute == minute && _lastTriggeredMinute != minuteKey)
        {
            _lastTriggeredMinute = minuteKey;
            IsRinging = true;
            FlashOn = true;
            _ringingSeconds = 0;
            return AlarmTickState.Started;
        }

        if (IsRinging)
        {
            _ringingSeconds++;
            if (_ringingSeconds >= AutoStopSeconds)
            {
                Silence();
                return AlarmTickState.Stopped;
            }

            FlashOn = !FlashOn;
            return AlarmTickState.Ringing;
        }

        return AlarmTickState.Idle;
    }

    public void Silence()
    {
        IsRinging = false;
        FlashOn = false;
        _ringingSeconds = 0;
    }

    public static string FormatTime(int hour, int minute) =>
        $"{Math.Clamp(hour, 0, 23):00}:{Math.Clamp(minute, 0, 59):00}";
}
