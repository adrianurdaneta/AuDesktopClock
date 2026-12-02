using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace FlipClock;

public partial class SettingsWindow : Window
{
    private sealed record TimeZoneOption(string? Id, string DisplayName);

    private readonly ClockWindow _clock;
    private readonly List<TimeZoneOption> _timeZones = new();
    private bool _loading = true;

    internal SettingsWindow(ClockWindow clock)
    {
        _clock = clock;
        InitializeComponent();

        try
        {
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/flipclock.ico"));
        }
        catch
        {
        }

        PopulateTimeZones();
        PopulateAlarmCombos();
        LoadFromClock();

        App.NtpTimeService.StateChanged += OnNtpStateChanged;
        App.WeatherService.WeatherUpdated += OnWeatherUpdated;

        UpdateNtpStatus();
        UpdateWeatherStatus();
        _loading = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.NtpTimeService.StateChanged -= OnNtpStateChanged;
        App.WeatherService.WeatherUpdated -= OnWeatherUpdated;
        base.OnClosed(e);
    }

    private void PopulateTimeZones()
    {
        _timeZones.Clear();
        _timeZones.Add(new TimeZoneOption(null, $"Sistema (local — {TimeZoneInfo.Local.DisplayName})"));
        foreach (var tz in TimeZoneInfo.GetSystemTimeZones())
            _timeZones.Add(new TimeZoneOption(tz.Id, tz.DisplayName));
        TimeZoneCombo.ItemsSource = _timeZones;
    }

    private void PopulateAlarmCombos()
    {
        AlarmHourCombo.ItemsSource = Enumerable.Range(0, 24).Select(h => h.ToString("00")).ToList();
        AlarmMinuteCombo.ItemsSource = Enumerable.Range(0, 60).Select(m => m.ToString("00")).ToList();
    }

    private void LoadFromClock()
    {
        var s = _clock.CurrentSettings;

        Hour12Switch.IsChecked = s.Hour12;
        SecondsSwitch.IsChecked = s.Seconds;

        var selectedTz = _timeZones.FirstOrDefault(t => string.Equals(t.Id, s.TimeZoneId, StringComparison.OrdinalIgnoreCase))
            ?? _timeZones[0];
        TimeZoneCombo.SelectedItem = selectedTz;

        NtpSwitch.IsChecked = s.UseNtpTime;
        NtpServerBox.Text = s.NtpServer;

        StyleBlackRadio.IsChecked = !_clock.IsWhiteStyle;
        StyleWhiteRadio.IsChecked = _clock.IsWhiteStyle;

        ScaleSlider.Value = Math.Clamp(_clock.CurrentScale, ScaleSlider.Minimum, ScaleSlider.Maximum);
        ScaleValueText.Text = $"{Math.Round(_clock.CurrentScale * 100)}%";
        CompactSwitch.IsChecked = _clock.IsCompact;

        WeatherSwitch.IsChecked = s.ShowWeather;
        WeatherCityBox.Text = s.WeatherCity;
        TempCelsiusRadio.IsChecked = !s.WeatherFahrenheit;
        TempFahrenheitRadio.IsChecked = s.WeatherFahrenheit;

        AlarmSwitch.IsChecked = s.AlarmOn;
        AlarmHourCombo.SelectedIndex = Math.Clamp(s.AlarmHour, 0, 23);
        AlarmMinuteCombo.SelectedIndex = Math.Clamp(s.AlarmMinute, 0, 59);

        var mode = s.SoundMode is "hour" or "off" ? s.SoundMode : "flip";
        SoundFlipRadio.IsChecked = mode == "flip";
        SoundHourRadio.IsChecked = mode == "hour";
        SoundOffRadio.IsChecked = mode == "off";

        TopmostSwitch.IsChecked = _clock.Topmost;
        TaskbarSwitch.IsChecked = _clock.IsOnTaskbar;
        ClickThroughSwitch.IsChecked = s.ClickThrough;
        AutostartSwitch.IsChecked = _clock.IsAutostartEnabled;
        SettingsPathText.Text = Settings.FilePath;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageClock == null) return;

        PageClock.Visibility = NavClock.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAppearance.Visibility = NavAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageWeather.Visibility = NavWeather.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAlarm.Visibility = NavAlarm.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSystem.Visibility = NavSystem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNtpStateChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(UpdateNtpStatus);

    private void OnWeatherUpdated(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(UpdateWeatherStatus);

    private void UpdateNtpStatus()
    {
        var ntp = App.NtpTimeService;
        NtpStatusText.Text = ntp.State switch
        {
            NtpSyncState.Disabled => "Desactivado — usando la hora local del sistema.",
            NtpSyncState.Syncing => $"Sincronizando con {ntp.Server}…",
            NtpSyncState.Synced => $"Sincronizado con {ntp.Server} (desfase {ntp.CurrentOffset.TotalMilliseconds:+0;-0;0} ms).",
            NtpSyncState.FallbackToSystem => $"Sin conexión ({ntp.LastError ?? "error desconocido"}) — usando hora local.",
            _ => "",
        };
    }

    private void UpdateWeatherStatus()
    {
        var weather = App.WeatherService;
        if (!weather.Enabled)
        {
            WeatherStatusText.Text = "Clima desactivado en el reloj.";
            return;
        }

        if (weather.Current is { } snap)
        {
            var useF = _clock.CurrentSettings.WeatherFahrenheit;
            WeatherStatusText.Text =
                $"{snap.City}: {snap.FormatCurrent(useF)} · {WeatherService.DescribeWmoCode(snap.WeatherCode)} · Máx/Mín {snap.FormatRange(useF)}";
            return;
        }

        WeatherStatusText.Text = string.IsNullOrWhiteSpace(weather.LastError)
            ? $"Consultando clima para {weather.City}…"
            : $"No se pudo actualizar ({weather.LastError}).";
    }

    // ---------- Reloj y hora ----------

    private void Hour12Switch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetHour12(Hour12Switch.IsChecked == true);
    }

    private void SecondsSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetSeconds(SecondsSwitch.IsChecked == true);
    }

    private void TimeZoneCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (TimeZoneCombo.SelectedItem is TimeZoneOption opt)
            _clock.SetTimeZone(opt.Id);
    }

    private void NtpSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetNtp(NtpSwitch.IsChecked == true, NtpServerBox.Text);
    }

    private void ApplyNtpButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetNtp(NtpSwitch.IsChecked == true, NtpServerBox.Text);
    }

    private void NtpServerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_loading)
            _clock.SetNtp(NtpSwitch.IsChecked == true, NtpServerBox.Text);
    }

    private void SyncNtpButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (NtpSwitch.IsChecked != true)
        {
            _loading = true;
            NtpSwitch.IsChecked = true;
            _loading = false;
            _clock.SetNtp(true, NtpServerBox.Text);
        }
        else
        {
            _ = App.NtpTimeService.SyncNowAsync();
        }
    }

    // ---------- Apariencia ----------

    private void StyleRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetStyle(StyleWhiteRadio.IsChecked == true ? Theme.White : Theme.Black);
    }

    private void CustomizeColorsButton_Click(object sender, RoutedEventArgs e)
    {
        _clock.OpenColorChooser();
    }

    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        ScaleValueText.Text = $"{Math.Round(e.NewValue * 100)}%";
        if (_loading) return;
        _clock.SetScale(e.NewValue);
    }

    private void ResetSizeButton_Click(object sender, RoutedEventArgs e)
    {
        _clock.ResetSize();
        _loading = true;
        ScaleSlider.Value = Math.Clamp(_clock.CurrentScale, ScaleSlider.Minimum, ScaleSlider.Maximum);
        ScaleValueText.Text = $"{Math.Round(_clock.CurrentScale * 100)}%";
        CompactSwitch.IsChecked = _clock.IsCompact;
        _loading = false;
    }

    private void CompactSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetCompact(CompactSwitch.IsChecked == true);
    }

    // ---------- Clima ----------

    private void WeatherSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetShowWeather(WeatherSwitch.IsChecked == true);
        UpdateWeatherStatus();
    }

    private void ApplyWeatherCityButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetWeatherConfig(WeatherCityBox.Text, TempFahrenheitRadio.IsChecked == true);
        UpdateWeatherStatus();
    }

    private void WeatherCityBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_loading)
        {
            _clock.SetWeatherConfig(WeatherCityBox.Text, TempFahrenheitRadio.IsChecked == true);
            UpdateWeatherStatus();
        }
    }

    private void TempUnitRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetWeatherConfig(WeatherCityBox.Text, TempFahrenheitRadio.IsChecked == true);
        UpdateWeatherStatus();
    }

    private void RefreshWeatherButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (WeatherSwitch.IsChecked != true)
        {
            _loading = true;
            WeatherSwitch.IsChecked = true;
            _loading = false;
            _clock.SetShowWeather(true);
        }
        _ = App.WeatherService.RefreshNowAsync();
    }

    // ---------- Alarma y sonido ----------

    private void AlarmSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetAlarmOn(AlarmSwitch.IsChecked == true);
    }

    private void AlarmTimeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        int hour = Math.Max(0, AlarmHourCombo.SelectedIndex);
        int minute = Math.Max(0, AlarmMinuteCombo.SelectedIndex);
        _clock.SetAlarmTime(hour, minute);
    }

    private void SetAlarmOnCardsButton_Click(object sender, RoutedEventArgs e)
    {
        _clock.EnterSetMode();
    }

    private void SoundRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var mode = SoundHourRadio.IsChecked == true ? "hour"
            : SoundOffRadio.IsChecked == true ? "off"
            : "flip";
        _clock.SetSoundMode(mode);
    }

    // ---------- Ventana y sistema ----------

    private void TopmostSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetTopmost(TopmostSwitch.IsChecked == true);
        _loading = true;
        TaskbarSwitch.IsChecked = _clock.IsOnTaskbar;
        _loading = false;
    }

    private void TaskbarSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetTaskbarPinned(TaskbarSwitch.IsChecked == true);
        _loading = true;
        TopmostSwitch.IsChecked = _clock.Topmost;
        CompactSwitch.IsChecked = _clock.IsCompact;
        ScaleSlider.Value = Math.Clamp(_clock.CurrentScale, ScaleSlider.Minimum, ScaleSlider.Maximum);
        ScaleValueText.Text = $"{Math.Round(_clock.CurrentScale * 100)}%";
        _loading = false;
    }

    private void ClickThroughSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetClickThrough(ClickThroughSwitch.IsChecked == true);
    }

    private void AutostartSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetAutostartEnabled(AutostartSwitch.IsChecked == true);
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Settings.FolderPath);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.FolderPath}\"") { UseShellExecute = true });
        }
        catch
        {
        }
    }
}
