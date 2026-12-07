using System.Diagnostics;
using System.Globalization;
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
    private sealed record CultureOption(string? Name, string DisplayName);
    private sealed record DateFormatOption(string Key, string DisplayName);

    private const string CustomDateFormatKey = "__custom__";

    private readonly ClockWindow _clock;
    private readonly List<TimeZoneOption> _timeZones = new();
    private readonly List<CultureOption> _cultures = new()
    {
        new(null, $"Sistema (Windows — {CultureInfo.CurrentCulture.DisplayName})"),
        new("es-ES", "Español (es-ES)"),
        new("en-US", "Inglés (en-US)"),
        new("fr-FR", "Francés (fr-FR)"),
        new("de-DE", "Alemán (de-DE)"),
        new("pt-BR", "Portugués (pt-BR)"),
        new("it-IT", "Italiano (it-IT)"),
    };
    private readonly List<DateFormatOption> _dateFormats = new()
    {
        new("", "Clásico (MARTES · 02 DIC)"),
        new("dd/MM/yyyy", "Corto (02/12/2026)"),
        new("yyyy-MM-dd", "ISO (2026-12-02)"),
        new("d MMM yyyy", "Compacto (2 DIC 2026)"),
        new("dddd, d MMMM", "Largo (MARTES, 2 DICIEMBRE)"),
        new(CustomDateFormatKey, "Personalizado…"),
    };
    private bool _loading = true;
    private CancellationTokenSource? _weatherSearchCts;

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
        CultureCombo.ItemsSource = _cultures;
        DateFormatCombo.ItemsSource = _dateFormats;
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
        _weatherSearchCts?.Cancel();
        _weatherSearchCts?.Dispose();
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
        SecondaryTimeZoneCombo.ItemsSource = _timeZones;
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

        var selectedCulture = _cultures.FirstOrDefault(c => string.Equals(c.Name, s.CultureName, StringComparison.OrdinalIgnoreCase))
            ?? _cultures[0];
        CultureCombo.SelectedItem = selectedCulture;

        var currentFormat = s.DateFormat ?? "";
        var presetFormat = _dateFormats.FirstOrDefault(f => f.Key != CustomDateFormatKey && f.Key == currentFormat);
        if (presetFormat != null)
        {
            DateFormatCombo.SelectedItem = presetFormat;
            CustomDateFormatPanel.Visibility = Visibility.Collapsed;
            CustomDateFormatBox.Text = "";
        }
        else
        {
            DateFormatCombo.SelectedItem = _dateFormats.Last();
            CustomDateFormatPanel.Visibility = Visibility.Visible;
            CustomDateFormatBox.Text = currentFormat;
        }
        UpdateDatePreview();

        NtpSwitch.IsChecked = s.UseNtpTime;
        NtpServerBox.Text = s.NtpServer;

        StyleBlackRadio.IsChecked = !_clock.IsWhiteStyle;
        StyleWhiteRadio.IsChecked = _clock.IsWhiteStyle;

        ScaleSlider.Value = Math.Clamp(_clock.CurrentScale, ScaleSlider.Minimum, ScaleSlider.Maximum);
        ScaleValueText.Text = $"{Math.Round(_clock.CurrentScale * 100)}%";
        OpacitySlider.Value = Math.Clamp(s.ClockOpacity, OpacitySlider.Minimum, OpacitySlider.Maximum);
        OpacityValueText.Text = $"{Math.Round(OpacitySlider.Value * 100)}%";
        CompactSwitch.IsChecked = _clock.IsCompact;

        DateScaleSlider.Value = Math.Clamp(s.DateTextScale, DateScaleSlider.Minimum, DateScaleSlider.Maximum);
        DateScaleValueText.Text = $"{Math.Round(DateScaleSlider.Value * 100)}%";
        DateColorBox.Text = s.DateTextColor ?? "";

        AlarmScaleSlider.Value = Math.Clamp(s.AlarmTextScale, AlarmScaleSlider.Minimum, AlarmScaleSlider.Maximum);
        AlarmScaleValueText.Text = $"{Math.Round(AlarmScaleSlider.Value * 100)}%";
        AlarmColorBox.Text = s.AlarmTextColor ?? "";

        WeatherScaleSlider.Value = Math.Clamp(s.WeatherTextScale, WeatherScaleSlider.Minimum, WeatherScaleSlider.Maximum);
        WeatherScaleValueText.Text = $"{Math.Round(WeatherScaleSlider.Value * 100)}%";
        WeatherColorBox.Text = s.WeatherTextColor ?? "";

        SecondaryClockSwitch.IsChecked = s.ShowSecondaryClock;
        SecondaryLabelBox.Text = s.SecondaryClockLabel;
        var selectedSecTz = _timeZones.FirstOrDefault(t => string.Equals(t.Id, s.SecondaryTimeZoneId, StringComparison.OrdinalIgnoreCase))
            ?? _timeZones[0];
        SecondaryTimeZoneCombo.SelectedItem = selectedSecTz;
        SecondaryWeatherSwitch.IsChecked = s.ShowSecondaryWeather;
        SecondaryWeatherSearchBox.Text = s.SecondaryWeatherCity;
        UpdateSecondaryLocationText();

        WeatherSwitch.IsChecked = s.ShowWeather;
        WeatherSearchBox.Text = s.WeatherCity;
        TempCelsiusRadio.IsChecked = !s.WeatherFahrenheit;
        TempFahrenheitRadio.IsChecked = s.WeatherFahrenheit;
        UpdateCurrentLocationText();
        RebuildRecentLocations();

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

        HoverPeekSwitch.IsChecked = s.HoverPeekEnabled;
        HoverPeekOpacitySlider.Value = Math.Clamp(s.HoverPeekOpacity, HoverPeekOpacitySlider.Minimum, HoverPeekOpacitySlider.Maximum);
        HoverPeekOpacityText.Text = $"{Math.Round(HoverPeekOpacitySlider.Value * 100)}%";
        RestorePositionButton.IsEnabled = _clock.CanRestorePreviousPosition;

        GlobalHotkeysSwitch.IsChecked = s.GlobalHotkeysEnabled;
        HotkeyVisibleBox.Text = s.HotkeyToggleVisible;
        HotkeyClickThroughBox.Text = s.HotkeyToggleClickThrough;
        HotkeySettingsBox.Text = s.HotkeyOpenSettings;
        HotkeyStatusText.Text = _clock.HotkeyStatusMessage;

        SettingsPathText.Text = Settings.FilePath;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageClock == null) return;

        PageClock.Visibility = NavClock.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAppearance.Visibility = NavAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageTexts.Visibility = NavTexts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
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
            var culture = ClockFace.ResolveCulture(_clock.CurrentSettings.CultureName);
            WeatherStatusText.Text =
                $"{snap.City}: {snap.FormatCurrent(useF)} · {WeatherService.DescribeWmoCode(snap.WeatherCode, culture)} · Máx/Mín {snap.FormatRange(useF)}";
            return;
        }

        WeatherStatusText.Text = string.IsNullOrWhiteSpace(weather.LastError)
            ? $"Consultando clima para {weather.City}…"
            : $"No se pudo actualizar ({weather.LastError}).";
    }

    private void UpdateDatePreview()
    {
        var cultureName = (CultureCombo.SelectedItem as CultureOption)?.Name;
        var formatKey = (DateFormatCombo.SelectedItem as DateFormatOption)?.Key ?? "";
        var pattern = formatKey == CustomDateFormatKey ? CustomDateFormatBox.Text : formatKey;
        var culture = ClockFace.ResolveCulture(cultureName);
        var (primary, secondary) = ClockFace.FormatHeaderDate(DateTime.Now, culture, pattern);
        DatePreviewText.Text = string.IsNullOrEmpty(secondary) ? primary : $"{primary} · {secondary}";
    }

    private void UpdateCurrentLocationText()
    {
        var s = _clock.CurrentSettings;
        var label = string.IsNullOrWhiteSpace(s.WeatherRegion) ? s.WeatherCity : s.WeatherRegion;
        CurrentLocationText.Text = s.WeatherLatitude.HasValue && s.WeatherLongitude.HasValue
            ? $"Actual: {label} ({s.WeatherLatitude.Value:F2}, {s.WeatherLongitude.Value:F2})"
            : $"Actual: {label}";
    }

    private void RebuildRecentLocations()
    {
        RecentLocationsPanel.Children.Clear();
        var recents = _clock.CurrentSettings.RecentWeatherLocations;
        if (recents.Count == 0)
        {
            RecentLocationsSection.Visibility = Visibility.Collapsed;
            return;
        }

        RecentLocationsSection.Visibility = Visibility.Visible;
        foreach (var loc in recents)
        {
            var btn = new Button
            {
                Content = loc.DisplayLabel,
                Style = (Style)Application.Current.FindResource("PanelButton"),
                Height = 28,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 6),
                FontSize = 12,
                Tag = loc,
            };
            btn.Click += (_, _) => SelectWeatherLocation(loc);
            RecentLocationsPanel.Children.Add(btn);
        }
    }

    private void SelectWeatherLocation(WeatherLocation loc)
    {
        _clock.SetWeatherLocation(loc, TempFahrenheitRadio.IsChecked == true);
        WeatherSearchBox.Text = loc.Name;
        LocationResultsList.Visibility = Visibility.Collapsed;
        LocationResultsList.ItemsSource = null;
        LocationSearchStatusText.Visibility = Visibility.Collapsed;
        UpdateCurrentLocationText();
        RebuildRecentLocations();
        UpdateWeatherStatus();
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

    private void CultureCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ApplyCultureAndDateFromUi();
    }

    private void DateFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (DateFormatCombo.SelectedItem is DateFormatOption opt)
        {
            CustomDateFormatPanel.Visibility = opt.Key == CustomDateFormatKey ? Visibility.Visible : Visibility.Collapsed;
            if (opt.Key == CustomDateFormatKey)
            {
                UpdateDatePreview();
                CustomDateFormatBox.Focus();
                return;
            }
            ApplyCultureAndDateFromUi();
        }
    }

    private void CustomDateFormatBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_loading)
            ApplyCultureAndDateFromUi();
    }

    private void ApplyCustomDateFormatButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyCultureAndDateFromUi();
    }

    private void ApplyCultureAndDateFromUi()
    {
        var cultureName = (CultureCombo.SelectedItem as CultureOption)?.Name;
        var formatKey = (DateFormatCombo.SelectedItem as DateFormatOption)?.Key ?? "";
        var pattern = formatKey == CustomDateFormatKey ? CustomDateFormatBox.Text : formatKey;
        _clock.SetCultureAndDateFormat(cultureName, pattern);
        UpdateDatePreview();
        UpdateWeatherStatus();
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

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        OpacityValueText.Text = $"{Math.Round(e.NewValue * 100)}%";
        if (_loading) return;
        _clock.SetClockOpacity(e.NewValue);
    }

    private void ResetOpacityButton_Click(object sender, RoutedEventArgs e)
    {
        OpacitySlider.Value = 1.0;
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

    private void WeatherSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_loading)
            _ = SearchWeatherLocationsAsync();
    }

    private void SearchLocationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _ = SearchWeatherLocationsAsync();
    }

    private void DetectLocationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _ = DetectWeatherLocationAsync();
    }

    private async Task SearchWeatherLocationsAsync()
    {
        var query = WeatherSearchBox.Text.Trim();
        if (query.Length < 2)
        {
            LocationSearchStatusText.Text = "Escribe al menos 2 letras para buscar una ciudad.";
            LocationSearchStatusText.Visibility = Visibility.Visible;
            LocationResultsList.Visibility = Visibility.Collapsed;
            return;
        }

        _weatherSearchCts?.Cancel();
        _weatherSearchCts?.Dispose();
        _weatherSearchCts = new CancellationTokenSource();
        var token = _weatherSearchCts.Token;

        SearchLocationButton.IsEnabled = false;
        DetectLocationButton.IsEnabled = false;
        LocationSearchStatusText.Text = $"Buscando «{query}»…";
        LocationSearchStatusText.Visibility = Visibility.Visible;

        try
        {
            var lang = ClockFace.ResolveCulture(_clock.CurrentSettings.CultureName).TwoLetterISOLanguageName;
            var results = await WeatherService.SearchLocationsAsync(query, lang, token);
            if (!IsLoaded || token.IsCancellationRequested) return;

            if (results.Count == 0)
            {
                LocationResultsList.ItemsSource = null;
                LocationResultsList.Visibility = Visibility.Collapsed;
                LocationSearchStatusText.Text = $"No se encontraron resultados para «{query}».";
            }
            else
            {
                LocationResultsList.ItemsSource = results;
                LocationResultsList.Visibility = Visibility.Visible;
                LocationSearchStatusText.Text = "Selecciona la ubicación exacta de la lista:";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsLoaded) return;
            LocationResultsList.Visibility = Visibility.Collapsed;
            LocationSearchStatusText.Text = $"Error al buscar ubicaciones: {ex.Message}";
        }
        finally
        {
            if (IsLoaded)
            {
                SearchLocationButton.IsEnabled = true;
                DetectLocationButton.IsEnabled = true;
            }
        }
    }

    private async Task DetectWeatherLocationAsync()
    {
        _weatherSearchCts?.Cancel();
        _weatherSearchCts?.Dispose();
        _weatherSearchCts = new CancellationTokenSource();
        var token = _weatherSearchCts.Token;

        SearchLocationButton.IsEnabled = false;
        DetectLocationButton.IsEnabled = false;
        LocationSearchStatusText.Text = "Detectando ubicación aproximada por IP…";
        LocationSearchStatusText.Visibility = Visibility.Visible;

        try
        {
            var detected = await WeatherService.DetectLocationByIpAsync(token);
            if (!IsLoaded || token.IsCancellationRequested) return;

            if (detected == null)
            {
                LocationSearchStatusText.Text = "No se pudo detectar la ubicación automáticamente.";
                return;
            }

            SelectWeatherLocation(detected);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsLoaded) return;
            LocationSearchStatusText.Text = $"Error al detectar ubicación: {ex.Message}";
        }
        finally
        {
            if (IsLoaded)
            {
                SearchLocationButton.IsEnabled = true;
                DetectLocationButton.IsEnabled = true;
            }
        }
    }

    private void LocationResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (LocationResultsList.SelectedItem is WeatherLocation loc)
            SelectWeatherLocation(loc);
    }

    private void TempUnitRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetWeatherConfig(_clock.CurrentSettings.WeatherCity, TempFahrenheitRadio.IsChecked == true);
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

    private void HoverPeekSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetHoverPeek(HoverPeekSwitch.IsChecked == true, HoverPeekOpacitySlider.Value);
    }

    private void HoverPeekOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (HoverPeekOpacityText == null) return;
        HoverPeekOpacityText.Text = $"{Math.Round(e.NewValue * 100)}%";
        if (_loading) return;
        _clock.SetHoverPeek(HoverPeekSwitch.IsChecked == true, e.NewValue);
    }

    private void SnapButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is Button { Tag: string tag } && Enum.TryParse<SnapPosition>(tag, out var pos))
        {
            _clock.SnapToPosition(pos);
            RestorePositionButton.IsEnabled = _clock.CanRestorePreviousPosition;
        }
    }

    private void RestorePositionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.RestorePreviousPosition();
        RestorePositionButton.IsEnabled = _clock.CanRestorePreviousPosition;
    }

    private void GlobalHotkeysSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyHotkeysFromUi();
    }

    private void ApplyHotkeysButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyHotkeysFromUi();
    }

    private void ApplyHotkeysFromUi()
    {
        _clock.SetGlobalHotkeys(
            GlobalHotkeysSwitch.IsChecked == true,
            HotkeyVisibleBox.Text,
            HotkeyClickThroughBox.Text,
            HotkeySettingsBox.Text);

        var s = _clock.CurrentSettings;
        HotkeyVisibleBox.Text = s.HotkeyToggleVisible;
        HotkeyClickThroughBox.Text = s.HotkeyToggleClickThrough;
        HotkeySettingsBox.Text = s.HotkeyOpenSettings;
        HotkeyStatusText.Text = _clock.HotkeyStatusMessage;
    }

    private void UpdateSecondaryLocationText()
    {
        var s = _clock.CurrentSettings;
        var label = string.IsNullOrWhiteSpace(s.SecondaryWeatherRegion) ? s.SecondaryWeatherCity : s.SecondaryWeatherRegion;
        SecondaryLocationText.Text = s.SecondaryWeatherLatitude.HasValue && s.SecondaryWeatherLongitude.HasValue
            ? $"Ciudad: {label} ({s.SecondaryWeatherLatitude.Value:F2}, {s.SecondaryWeatherLongitude.Value:F2})"
            : $"Ciudad: {label}";
    }

    // ---------- Segunda hora y clima secundario ----------

    private void SecondaryClockSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplySecondaryClockFromUi();
    }

    private void SecondaryTimeZoneCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ApplySecondaryClockFromUi();
    }

    private void ApplySecondaryClockButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplySecondaryClockFromUi();
    }

    private void ApplySecondaryClockFromUi()
    {
        var tzId = (SecondaryTimeZoneCombo.SelectedItem as TimeZoneOption)?.Id;
        _clock.SetSecondaryClock(SecondaryClockSwitch.IsChecked == true, SecondaryLabelBox.Text, tzId);
    }

    private void SecondaryWeatherSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _clock.SetSecondaryWeatherEnabled(SecondaryWeatherSwitch.IsChecked == true);
    }

    private void SecondaryWeatherSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_loading)
            _ = SearchSecondaryLocationsAsync();
    }

    private void SearchSecondaryLocationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _ = SearchSecondaryLocationsAsync();
    }

    private async Task SearchSecondaryLocationsAsync()
    {
        var query = SecondaryWeatherSearchBox.Text.Trim();
        if (query.Length < 2)
        {
            SecondaryLocationStatusText.Text = "Escribe al menos 2 letras para buscar una ciudad.";
            SecondaryLocationStatusText.Visibility = Visibility.Visible;
            SecondaryLocationResultsList.Visibility = Visibility.Collapsed;
            return;
        }

        _weatherSearchCts?.Cancel();
        _weatherSearchCts?.Dispose();
        _weatherSearchCts = new CancellationTokenSource();
        var token = _weatherSearchCts.Token;

        SearchSecondaryLocationButton.IsEnabled = false;
        SecondaryLocationStatusText.Text = $"Buscando «{query}»…";
        SecondaryLocationStatusText.Visibility = Visibility.Visible;

        try
        {
            var lang = ClockFace.ResolveCulture(_clock.CurrentSettings.CultureName).TwoLetterISOLanguageName;
            var results = await WeatherService.SearchLocationsAsync(query, lang, token);
            if (!IsLoaded || token.IsCancellationRequested) return;

            if (results.Count == 0)
            {
                SecondaryLocationResultsList.ItemsSource = null;
                SecondaryLocationResultsList.Visibility = Visibility.Collapsed;
                SecondaryLocationStatusText.Text = $"No se encontraron resultados para «{query}».";
            }
            else
            {
                SecondaryLocationResultsList.ItemsSource = results;
                SecondaryLocationResultsList.Visibility = Visibility.Visible;
                SecondaryLocationStatusText.Text = "Selecciona la ubicación exacta:";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsLoaded) return;
            SecondaryLocationResultsList.Visibility = Visibility.Collapsed;
            SecondaryLocationStatusText.Text = $"Error al buscar ubicaciones: {ex.Message}";
        }
        finally
        {
            if (IsLoaded)
                SearchSecondaryLocationButton.IsEnabled = true;
        }
    }

    private void SecondaryLocationResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (SecondaryLocationResultsList.SelectedItem is not WeatherLocation loc) return;

        _clock.SetSecondaryWeatherLocation(loc);
        SecondaryWeatherSearchBox.Text = loc.Name;
        SecondaryLocationResultsList.Visibility = Visibility.Collapsed;
        SecondaryLocationResultsList.ItemsSource = null;
        SecondaryLocationStatusText.Visibility = Visibility.Collapsed;
        UpdateSecondaryLocationText();
    }

    // ---------- Textos y tipografía ----------

    private void TextScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DateScaleValueText == null || AlarmScaleValueText == null || WeatherScaleValueText == null) return;
        DateScaleValueText.Text = $"{Math.Round(DateScaleSlider.Value * 100)}%";
        AlarmScaleValueText.Text = $"{Math.Round(AlarmScaleSlider.Value * 100)}%";
        WeatherScaleValueText.Text = $"{Math.Round(WeatherScaleSlider.Value * 100)}%";
        if (_loading) return;
        ApplyTextStylesFromUi();
    }

    private void ApplyTextColorsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyTextStylesFromUi();
    }

    private void TextColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is not Button { Tag: string tag }) return;
        var parts = tag.Split(':', 2);
        if (parts.Length != 2) return;

        switch (parts[0])
        {
            case "Date": DateColorBox.Text = parts[1]; break;
            case "Alarm": AlarmColorBox.Text = parts[1]; break;
            case "Weather": WeatherColorBox.Text = parts[1]; break;
        }
        ApplyTextStylesFromUi();
    }

    private void ResetTextsButton_Click(object sender, RoutedEventArgs e)
    {
        _clock.ResetTextStyles();
        _loading = true;
        DateScaleSlider.Value = 1.0;
        AlarmScaleSlider.Value = 1.0;
        WeatherScaleSlider.Value = 1.0;
        DateScaleValueText.Text = "100%";
        AlarmScaleValueText.Text = "100%";
        WeatherScaleValueText.Text = "100%";
        DateColorBox.Text = "";
        AlarmColorBox.Text = "";
        WeatherColorBox.Text = "";
        _loading = false;
    }

    private void ApplyTextStylesFromUi()
    {
        _clock.SetTextStyles(
            DateScaleSlider.Value, DateColorBox.Text,
            AlarmScaleSlider.Value, AlarmColorBox.Text,
            WeatherScaleSlider.Value, WeatherColorBox.Text);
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
