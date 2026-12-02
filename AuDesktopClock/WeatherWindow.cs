using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace FlipClock;

/// <summary>
/// Compact dark dialog for choosing the weather city and temperature unit.
/// </summary>
internal sealed class WeatherWindow : Window
{
    private readonly TextBox _cityBox;
    private readonly CheckBox _fahrenheitBox;

    public WeatherWindow(string initialCity, bool useFahrenheit)
    {
        Title = "Weather city";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1D));
        Foreground = new SolidColorBrush(Color.FromRgb(0xED, 0xEA, 0xE3));
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;

        var panel = new StackPanel { Width = 280, Margin = new Thickness(16) };

        panel.Children.Add(new TextBlock
        {
            Text = "Ciudad (ej. Madrid, Caracas, Tokyo)",
            Margin = new Thickness(0, 0, 0, 6),
        });

        _cityBox = new TextBox
        {
            Text = initialCity,
            Style = (Style)Application.Current.FindResource("PanelTextBox"),
        };
        panel.Children.Add(_cityBox);

        _fahrenheitBox = new CheckBox
        {
            Content = "Mostrar en Fahrenheit (°F)",
            IsChecked = useFahrenheit,
            Foreground = Foreground,
            Margin = new Thickness(0, 12, 0, 0),
        };
        panel.Children.Add(_fahrenheitBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
        };
        var cancel = new Button
        {
            Content = "Cancelar",
            IsCancel = true,
            Style = (Style)Application.Current.FindResource("PanelButton"),
            Margin = new Thickness(0, 0, 8, 0),
        };
        var save = new Button
        {
            Content = "Guardar",
            IsDefault = true,
            Style = (Style)Application.Current.FindResource("PanelButtonPrimary"),
        };
        save.Click += (_, _) => DialogResult = true;

        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);

        Content = panel;
        Loaded += (_, _) =>
        {
            _cityBox.Focus();
            _cityBox.SelectAll();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
    }

    public string SelectedCity => string.IsNullOrWhiteSpace(_cityBox.Text) ? "Madrid" : _cityBox.Text.Trim();
    public bool UseFahrenheit => _fahrenheitBox.IsChecked == true;
}
