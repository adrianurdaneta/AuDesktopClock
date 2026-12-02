using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopClock;

/// <summary>
/// Composite split-flap clock face with hours, minutes, optional seconds and optional date bar.
/// </summary>
public partial class FlipClockView : UserControl
{
    private static readonly Color AlarmFlashColor = Color.FromRgb(0xFF, 0x3B, 0x2F);

    public FlipClockView()
    {
        InitializeComponent();
    }

    public void Update(
        FlipClockDisplay display,
        Color tileColor,
        Color digitColor,
        bool isAlarmFlashing,
        FontFamily fontFamily,
        FontWeight fontWeight)
    {
        var effectiveDigitColor = isAlarmFlashing ? AlarmFlashColor : digitColor;
        var hasSeconds = !string.IsNullOrEmpty(display.Seconds);

        HoursTile.SetState(display.Hours, string.Empty, tileColor, effectiveDigitColor, fontFamily, fontWeight);
        MinutesTile.SetState(display.Minutes, hasSeconds ? string.Empty : display.Meridiem, tileColor, effectiveDigitColor, fontFamily, fontWeight);

        if (hasSeconds)
        {
            SecondsTile.Visibility = Visibility.Visible;
            SecondsTile.SetState(display.Seconds, display.Meridiem, tileColor, effectiveDigitColor, fontFamily, fontWeight);
        }
        else
        {
            SecondsTile.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrEmpty(display.DateText))
        {
            DateBorder.Visibility = Visibility.Visible;
            DateTextBlock.Text = display.DateText;
            DateTextBlock.FontFamily = fontFamily;
        }
        else
        {
            DateBorder.Visibility = Visibility.Collapsed;
        }
    }
}
