using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopClock;

/// <summary>
/// A single split-flap tile displaying two digits with a Sense-style split-flap flip animation on change.
/// </summary>
public partial class FlipTileControl : UserControl
{
    private string _currentText;
    private Color _lastTileColor;
    private bool _hasPalette;

    public FlipTileControl()
    {
        InitializeComponent();
    }

    public void SetState(string text, string cornerBadge, Color tileColor, Color digitColor, FontFamily fontFamily, FontWeight fontWeight)
    {
        text ??= string.Empty;
        ApplyTypography(digitColor, fontFamily, fontWeight);
        ApplyPaletteIfNeeded(tileColor);

        CornerBadgeText.Text = cornerBadge ?? string.Empty;
        CornerBadgeText.Visibility = string.IsNullOrEmpty(cornerBadge) ? Visibility.Collapsed : Visibility.Visible;

        if (_currentText == null)
        {
            _currentText = text;
            StaticTopText.Text = text;
            StaticBottomText.Text = text;
            AnimatedTopFlap.Visibility = Visibility.Collapsed;
            AnimatedBottomFlap.Visibility = Visibility.Collapsed;
            return;
        }

        if (_currentText == text)
            return;

        var previous = _currentText;
        _currentText = text;

        RunFlipAnimation(previous, text);
    }

    private void ApplyTypography(Color digitColor, FontFamily fontFamily, FontWeight fontWeight)
    {
        var brush = new SolidColorBrush(digitColor);
        brush.Freeze();

        foreach (var tb in new[] { StaticTopText, StaticBottomText, AnimatedTopText, AnimatedBottomText })
        {
            tb.Foreground = brush;
            tb.FontFamily = fontFamily;
            tb.FontWeight = fontWeight;
        }

        CornerBadgeText.Foreground = brush;
        CornerBadgeText.FontFamily = fontFamily;
    }

    private void ApplyPaletteIfNeeded(Color tileColor)
    {
        if (_hasPalette && _lastTileColor == tileColor)
            return;

        _hasPalette = true;
        _lastTileColor = tileColor;

        var palette = FlipClockState.DeriveTilePalette(tileColor);

        var topBrush = new LinearGradientBrush(palette.TopStart, palette.TopEnd, 90);
        topBrush.Freeze();
        var bottomBrush = new LinearGradientBrush(palette.BottomStart, palette.BottomEnd, 90);
        bottomBrush.Freeze();
        var borderBrush = new SolidColorBrush(palette.BorderColor);
        borderBrush.Freeze();
        var hingeBrush = new SolidColorBrush(palette.HingeColor);
        hingeBrush.Freeze();

        TopBackground.Background = topBrush;
        AnimatedTopBackground.Background = topBrush;
        BottomBackground.Background = bottomBrush;
        AnimatedBottomBackground.Background = bottomBrush;
        CardBorder.BorderBrush = borderBrush;
        HingeLine.Background = hingeBrush;
    }

    private void RunFlipAnimation(string previous, string next)
    {
        TopFlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        BottomFlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        StaticTopText.Text = next;
        StaticBottomText.Text = previous;
        AnimatedTopText.Text = previous;
        AnimatedBottomText.Text = next;

        AnimatedTopFlap.Visibility = Visibility.Visible;
        AnimatedBottomFlap.Visibility = Visibility.Collapsed;
        TopFlipScale.ScaleY = 1;
        BottomFlipScale.ScaleY = 0;

        var topAnim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
        };

        topAnim.Completed += (_, _) =>
        {
            if (_currentText != next)
                return;

            AnimatedTopFlap.Visibility = Visibility.Collapsed;
            AnimatedBottomFlap.Visibility = Visibility.Visible;

            var bottomAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            };

            bottomAnim.Completed += (_, _) =>
            {
                if (_currentText != next)
                    return;

                StaticBottomText.Text = next;
                AnimatedBottomFlap.Visibility = Visibility.Collapsed;
            };

            BottomFlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, bottomAnim);
        };

        TopFlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, topAnim);
    }
}
