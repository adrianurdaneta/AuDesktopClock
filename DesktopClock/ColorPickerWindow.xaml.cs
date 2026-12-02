using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopClock.Utilities;

namespace DesktopClock;

/// <summary>
/// A compact color picker: a saturation and brightness field, a hue strip, a hex box and the last colors used.
/// The color is reported while it is being chosen, so the clock can show it live.
/// </summary>
public partial class ColorPickerWindow : Window
{
    private readonly Action<Color> _preview;
    private double _hue, _saturation, _value;
    private bool _updating;

    public ColorPickerWindow(Color initial, IEnumerable<Color> recent, Action<Color> preview)
    {
        InitializeComponent();
        _preview = preview;

        Pad.Picked += (s, v) => Choose(_hue, s, v);
        Hue.Picked += hue => Choose(hue, _saturation, _value);

        var any = false;
        foreach (var color in recent)
        {
            any = true;
            RecentPanel.Children.Add(CreateRecentButton(color));
        }

        RecentLabel.Visibility = RecentPanel.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

        Hsv.FromColor(initial, ref _hue, out _saturation, out _value);
        Refresh(updatePreview: false);
    }

    /// <summary>
    /// The color to keep when the window was accepted.
    /// </summary>
    public Color SelectedColor => Hsv.ToColor(_hue, _saturation, _value);

    private Button CreateRecentButton(Color color)
    {
        var swatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(4),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(color),
        };

        var button = new Button
        {
            Style = (Style)FindResource("ColorSwatchButton"),
            Content = swatch,
            Margin = new Thickness(0, 0, 6, 6),
            ToolTip = Hsv.ToHex(color),
        };
        AutomationProperties.SetName(button, Hsv.ToHex(color));
        button.Click += (_, _) =>
        {
            Hsv.FromColor(color, ref _hue, out _saturation, out _value);
            Refresh();
        };

        return button;
    }

    private void Window_SourceInitialized(object sender, EventArgs e)
    {
        ThemeManager.ApplyTitleBarTheme(this);
        ThemeManager.ApplyThemedBackgroundErase(this);
    }

    private void Choose(double hue, double saturation, double value)
    {
        _hue = hue;
        _saturation = saturation;
        _value = value;
        Refresh();
    }

    private void Refresh(bool updatePreview = true)
    {
        var color = SelectedColor;
        _updating = true;
        try
        {
            Pad.SetColor(_hue, _saturation, _value);
            Hue.SetHue(_hue);
            Preview.Background = new SolidColorBrush(color);

            // Typing in the box shouldn't rewrite it under the cursor, so it only follows the other controls.
            if (!HexBox.IsKeyboardFocusWithin)
                HexBox.Text = Hsv.ToHex(color);
        }
        finally
        {
            _updating = false;
        }

        if (updatePreview)
            _preview?.Invoke(color);
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !Hsv.TryParseHex(HexBox.Text, out var color))
            return;

        Hsv.FromColor(color, ref _hue, out _saturation, out _value);
        Refresh();
    }

    private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
