using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopClock.Properties;
using DesktopClock.Utilities;
using H.NotifyIcon;
using Microsoft.Win32;
using WpfWindowPlacement;

namespace DesktopClock;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly SystemClockTimer _systemClockTimer;
    private TaskbarIcon _trayIcon;
    private TimeZoneInfo _timeZone;
    private CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly AlertAudioPlayer _audioPlayer;
    private DateTimeOffset _previousSecond;
    private bool _soundFailed;
    private PixelShifter _pixelShifter;
    private bool _toldHowToShow;
    private FullscreenHideManager _fullscreenHideManager;
    private DesktopPinner _desktopPinner;
    private readonly WheelNotches _wheelNotches = new();
    private readonly DailyAlarm _dailyAlarm = new();
    private ResizeEdge _resizeEdge;
    private System.Windows.Point _resizeStartScreenPoint;
    private int _resizeStartHeight;
    private double _resizeStartWidth;
    private double _resizeStartLeft;
    private double _resizeStartTop;
    private double _resizeStartRight;
    private double _resizeStartBottom;

#pragma warning disable CS0067 // The event 'MainWindow.PropertyChanged' is never used. Handled by Fody.
    public event PropertyChangedEventHandler PropertyChanged;
#pragma warning restore CS0067

    /// <summary>
    /// The current date and time in the selected time zone, or the formatted countdown text.
    /// </summary>
    public string CurrentTimeOrCountdownString { get; set; }

    public bool IsAlarmRinging { get; set; }
    public bool IsAlarmFlashing { get; set; }

    // The menu shared by the clock and the tray icon binds to these.
    public ICommand CopyToClipboardCommand { get; }
    public ICommand HideForNowCommand { get; }
    public ICommand ToggleTaskbarDockCommand { get; }
    public ICommand OpenSettingsWindowCommand { get; }
    public ICommand OpenReleasesPageCommand { get; }
    public ICommand OpenIssueTrackerCommand { get; }
    public ICommand ExitCommand { get; }

    public MainWindow()
    {
        CopyToClipboardCommand = new RelayCommand(CopyToClipboard);
        HideForNowCommand = new RelayCommand(HideForNow);
        ToggleTaskbarDockCommand = new RelayCommand(ToggleTaskbarDock);
        OpenSettingsWindowCommand = new RelayCommand(OpenSettingsWindow);
        OpenReleasesPageCommand = new RelayCommand(OpenReleasesPage);
        OpenIssueTrackerCommand = new RelayCommand(OpenIssueTracker);
        ExitCommand = new RelayCommand(Exit);

        InitializeComponent();
        DataContext = this;
        _audioPlayer = new AlertAudioPlayer(Dispatcher);

        _timeZone = Settings.Default.TimeZoneInfo;

        Settings.Default.PropertyChanged += Settings_PropertyChanged;

        ApplyWindowVisibilitySettings();

        // Point the startup entry at this exe again, since a portable copy may have been moved since it was turned on.
        if (Settings.Default.RunOnStartup)
            App.SetRunOnStartup(true);

        // Restore the last displayed text so the window starts near its previous size.
        CurrentTimeOrCountdownString = Settings.Default.LastDisplay;

        _systemClockTimer = new(() => App.NtpTimeService.GetCurrentTime());
        _systemClockTimer.SecondChanged += SystemClockTimer_SecondChanged;

        App.NtpTimeService.StateChanged += NtpTimeService_StateChanged;
        App.NtpTimeService.Configure(Settings.Default.UseNtpTime, Settings.Default.NtpServer);

        // The context menu is shared between right-clicking the window and the tray icon.
        ContextMenu = Resources["MainContextMenu"] as ContextMenu;

        ConfigureTrayIcon();

        // Rebuild the tray menu when the system theme changes; unlike the window's own menu, it lives outside any window tree so its colors never refresh on their own.
        ThemeManager.ThemeChanged += ThemeManager_ThemeChanged;

        SystemEvents.TimeChanged += SystemEvents_TimeChanged;
        SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
    }

    /// <summary>
    /// Picks up a new Windows regional format, such as a switch to a 24-hour clock, which .NET otherwise keeps until the app restarts.
    /// </summary>
    private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.Locale)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            // The first run saves the regional default format, so move a clock still on it to the new default.
            var wasDefaultFormat = Settings.Default.Format == FormatPresets.DefaultClockFormat(_culture);

            // WPF pins the culture it started with on this thread and the timer's, so ask Windows for the new one and pass it along directly.
            CultureInfo.CurrentCulture.ClearCachedData();
            var name = new StringBuilder(LOCALE_NAME_MAX_LENGTH);
            if (GetUserDefaultLocaleName(name, name.Capacity) == 0)
                return;

            try
            {
                CultureInfo.CurrentCulture = _culture = new CultureInfo(name.ToString());
            }
            catch (CultureNotFoundException)
            {
                return;
            }

            if (wasDefaultFormat)
                Settings.Default.Format = FormatPresets.DefaultClockFormat(_culture);

            UpdateTimeString();
        }));
    }

    private const int LOCALE_NAME_MAX_LENGTH = 85;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetUserDefaultLocaleName(StringBuilder localeName, int size);

    /// <summary>
    /// Picks up a new Windows time zone, such as after traveling, which .NET otherwise keeps until the app restarts.
    /// </summary>
    private void SystemEvents_TimeChanged(object sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TimeZoneInfo.ClearCachedData();
            _timeZone = Settings.Default.TimeZoneInfo;
            UpdateTimeString();

            if (Settings.Default.UseNtpTime)
                _ = App.NtpTimeService.SyncNowAsync();
        }));
    }

    /// <summary>
    /// Swaps in a fresh tray context menu so it picks up the new palette after a system theme change.
    /// </summary>
    private void ThemeManager_ThemeChanged(object sender, EventArgs e)
    {
        // A new instance (x:Shared="False") resolves its DynamicResource colors against the current palette when it next opens.
        var menu = Resources["MainContextMenu"] as ContextMenu;
        menu.DataContext = this;
        _trayIcon.ContextMenu = menu;
    }

    /// <summary>
    /// Copies the current time string to the clipboard.
    /// </summary>
    public void CopyToClipboard()
    {
        try
        {
            Clipboard.SetText(CurrentTimeOrCountdownString);
        }
        catch
        {
            TryShowNotification(Loc.Get("CopyFailedTitle"), Loc.Get("CopyFailedMessage"));
        }
    }

    /// <summary>
    /// Minimizes the window.
    /// </summary>
    public void HideForNow()
    {
        this.HideFromScreen();
        ApplyWindowVisibilitySettings();

        // Without a taskbar button the tray icon is the only way back, so say so the first time.
        if (!_toldHowToShow && (!Settings.Default.ShowInTaskbar || Settings.Default.HideFromAltTab))
        {
            _toldHowToShow = true;
            TryShowNotification(Loc.Get("StartHiddenTitle"), Loc.Get("StartHiddenMessage"));
        }
    }

    /// <summary>
    /// Brings the clock back after it was hidden or minimized.
    /// </summary>
    public void ShowClock()
    {
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>
    /// Brings the clock back and opens its settings, for when DesktopClock is started again while it's running.
    /// </summary>
    public void ShowClockAndSettings()
    {
        ShowClock();
        OpenSettingsWindow();
    }

    /// <summary>
    /// Opens a new settings window or activates the existing one.
    /// </summary>
    public void OpenSettingsWindow()
    {
        App.ShowSingletonWindow<SettingsWindow>();
    }

    public void OpenReleasesPage()
    {
        OpenUrl("https://github.com/danielchalmers/DesktopClock/releases");
    }

    public void OpenIssueTracker()
    {
        OpenUrl("https://github.com/danielchalmers/DesktopClock/issues");
    }

    /// <summary>
    /// Closes the app.
    /// </summary>
    public void Exit()
    {
        Application.Current.Shutdown();
    }

    public PixelShifter PixelShifter => Settings.Default.BurnInMitigation ? (_pixelShifter ??= new()) : null;

    protected override void OnClosed(EventArgs e)
    {
        Settings.Default.PropertyChanged -= Settings_PropertyChanged;
        App.NtpTimeService.StateChanged -= NtpTimeService_StateChanged;
        ThemeManager.ThemeChanged -= ThemeManager_ThemeChanged;
        SystemEvents.TimeChanged -= SystemEvents_TimeChanged;
        SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;

        _systemClockTimer.SecondChanged -= SystemClockTimer_SecondChanged;
        _systemClockTimer.Dispose();

        _audioPlayer.Dispose();
        _desktopPinner?.Dispose();

        base.OnClosed(e);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        ApplyWindowVisibilitySettings();
    }

    private void ConfigureTrayIcon()
    {
        // Construct the tray icon from the XAML resources.
        _trayIcon = Resources["TrayIcon"] as TaskbarIcon;
        _trayIcon.ContextMenu = Resources["MainContextMenu"] as ContextMenu;
        _trayIcon.ContextMenu.DataContext = this;
        try
        {
            _trayIcon.ForceCreate(enablesEfficiencyMode: false);
        }
        catch (InvalidOperationException)
        {
            // The taskbar isn't there yet, such as early in sign-in, and the icon is added once it starts.
        }

        _trayIcon.TrayLeftMouseDoubleClick += (_, _) => ShowClock();
    }

    /// <summary>
    /// Handles setting changes.
    /// </summary>
    private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.Default.TimeZone):
                _timeZone = Settings.Default.TimeZoneInfo;
                UpdateTimeString();
                break;

            case nameof(Settings.Default.UseNtpTime):
            case nameof(Settings.Default.NtpServer):
                App.NtpTimeService.Configure(Settings.Default.UseNtpTime, Settings.Default.NtpServer);
                break;

            case nameof(Settings.Default.Format):
            case nameof(Settings.Default.CountdownFormat):
                UpdateTimeString();
                break;

            case nameof(Settings.Default.ShowInTaskbar):
            case nameof(Settings.Default.HideFromAltTab):
                ApplyWindowVisibilitySettings();
                break;

            case nameof(Settings.Default.ClickThrough):
                this.SetClickThrough(Settings.Default.ClickThrough);
                UpdateHoverControlsVisibility();
                break;

            // Always on top and Pin to desktop pull the clock in opposite directions, so turning one on turns the other off.
            case nameof(Settings.Default.Topmost):
                if (Settings.Default.Topmost)
                    Settings.Default.PinToDesktop = false;
                else if (Settings.Default.DockedOnTaskbar)
                    UndockFromTaskbar();
                UpdateDesktopPinner();
                UpdateHoverControlsVisibility();
                break;

            case nameof(Settings.Default.AlarmEnabled):
                if (!Settings.Default.AlarmEnabled)
                    SilenceAlarm();
                UpdateHoverControlsVisibility();
                break;

            case nameof(Settings.Default.Height):
            case nameof(Settings.Default.DockedOnTaskbar):
                UpdateHoverControlsVisibility();
                break;

            case nameof(Settings.Default.PinToDesktop):
                if (Settings.Default.PinToDesktop)
                    Settings.Default.Topmost = false;
                UpdateDesktopPinner();
                break;

            case nameof(Settings.Default.RunOnStartup):
                App.SetRunOnStartup(Settings.Default.RunOnStartup);
                break;

            case nameof(Settings.Default.HideWhenFullscreen):
                _fullscreenHideManager ??= new FullscreenHideManager(this);
                _fullscreenHideManager.TryUpdate();
                break;

            case nameof(Settings.Default.CountdownTo):
                UpdateTimeString();
                break;

            case nameof(Settings.Default.WavFilePath):
            case nameof(Settings.Default.WavFileInterval):
            case nameof(Settings.Default.PlaySoundOnCountdown):
            case nameof(Settings.Default.SoundMaxDurationSeconds):
                ResetSoundPlayer();
                break;

            case nameof(Settings.Default.SoundVolume):
                _audioPlayer.SetVolume(Settings.Default.SoundVolume);
                break;

            case nameof(Settings.Default.AcrylicEnabled):
            case nameof(Settings.Default.BackgroundEnabled):
            case nameof(Settings.Default.OuterColor):
            case nameof(Settings.Default.BackgroundOpacity):
            case nameof(Settings.Default.BackgroundCornerRadius):
                ApplyBackdrop();
                ApplyAutoTextContrast();
                UpdateTimeString();
                break;

            case nameof(Settings.Default.AutoTextContrast):
                ApplyAutoTextContrast();
                break;

            case nameof(Settings.Default.FlipClockMode):
            case nameof(Settings.Default.FlipClockShowSeconds):
            case nameof(Settings.Default.FlipClockUse12Hour):
            case nameof(Settings.Default.FlipClockShowDate):
            case nameof(Settings.Default.TextColor):
            case nameof(Settings.Default.FontFamily):
            case nameof(Settings.Default.FontWeight):
                UpdateTimeString();
                break;
        }
    }

    /// <summary>
    /// Switches the text to light or dark when the option is on, so it stays readable on the background color.
    /// </summary>
    private static void ApplyAutoTextContrast()
    {
        var settings = Settings.Default;
        if (ClockTheme.AutoTextColor(settings.AutoTextContrast, settings.BackgroundEnabled, settings.OuterColor, settings.TextColor) is { } text)
            settings.TextColor = text;
    }

    /// <summary>
    /// Runs when the system clock timer ticks each second.
    /// </summary>
    /// <remarks>
    /// This runs on the timer's thread, so work for the window goes to the UI thread with BeginInvoke. Invoke would wait for it, and throws when the app shuts down first, such as on a tick during the save on exit.
    /// </remarks>
    private void SystemClockTimer_SecondChanged(object sender, DateTimeOffset second)
    {
        UpdateTimeString(second);

        ProcessDailyAlarm(second);

        TryShiftPixels(second);

        TryPlaySound(second);

        if (Settings.Default.HideWhenFullscreen)
        {
            _fullscreenHideManager ??= new FullscreenHideManager(this);
            _fullscreenHideManager.TryUpdate();
        }

        // After the fullscreen check, so a clock that is about to hide is never raised over the fullscreen app first.
        TryReassertTopmost();
    }

    /// <summary>
    /// Starts or stops keeping the clock on the desktop, where Always on top wins if a hand-edited file turns both on.
    /// </summary>
    private void UpdateDesktopPinner()
    {
        if (Settings.Default.PinToDesktop && !Settings.Default.Topmost)
        {
            _desktopPinner ??= new DesktopPinner(this);
        }
        else
        {
            _desktopPinner?.Dispose();
            _desktopPinner = null;
        }
    }

    /// <summary>
    /// Drops the sound player after the sound settings change, so the next sound uses them.
    /// </summary>
    private void ResetSoundPlayer()
    {
        _audioPlayer.Reset();
        _soundFailed = false;
    }

    /// <summary>
    /// Plays a sound when the interval or countdown match.
    /// </summary>
    private void TryPlaySound(DateTimeOffset second)
    {
        // Track every tick, so turning the sound on later doesn't play for a countdown that ended before.
        var previous = _previousSecond;
        _previousSecond = second;

        var path = FileUtil.UnquotePath(Settings.Default.WavFilePath);
        if (string.IsNullOrWhiteSpace(path) || (Settings.Default.WavFileInterval == default && !Settings.Default.PlaySoundOnCountdown))
            return;

        if (!DateTimeUtil.IsNowOrCountdownOnInterval(second, previous, Settings.Default.CountdownTo, Settings.Default.WavFileInterval, _timeZone))
            return;

        _audioPlayer.Play(
            path,
            Settings.Default.SoundVolume,
            Settings.Default.SoundMaxDurationSeconds,
            () =>
            {
                // Keep trying in case the file comes back, but only say so once until the sound settings change.
                if (!_soundFailed)
                    TryShowNotification(Loc.Get("SoundFailedTitle"), Loc.Get("SoundFailedMessage"));

                _soundFailed = true;
            });
    }

    /// <summary>
    /// Puts the clock back above the taskbar, which buries it whenever the shell raises itself.
    /// </summary>
    /// <remarks>
    /// Checking every second rather than reacting to a foreground event is deliberate: the shell also raises itself without changing the foreground, as an auto-hide taskbar does, and reasserting mid-switch gets undone anyway.
    /// </remarks>
    private void TryReassertTopmost()
    {
        if (!Settings.Default.Topmost)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            // Check again on the UI thread, because Stay on top may have been turned off while this was queued, and raising a window that isn't topmost would make it topmost again.
            if (Topmost && IsVisible && WindowState != WindowState.Minimized)
                this.ReassertTopmost();
        }));
    }

    private void TryShiftPixels(DateTimeOffset second)
    {
        if (!Settings.Default.BurnInMitigation || second.Second != 0)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible || WindowState == WindowState.Minimized)
                return;

            PixelShifter?.ApplyShift(this);
        }));
    }

    private void NtpTimeService_StateChanged(object sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(UpdateTimeString));
    }

    /// <summary>
    /// Shows the current second right away, such as after a setting changes, instead of waiting for the next tick.
    /// </summary>
    private void UpdateTimeString() => UpdateTimeString(App.NtpTimeService.GetCurrentTime().TruncateToSecond());

    /// <summary>
    /// Shows the given whole second, so a countdown reads exact seconds no matter when in the second the tick landed.
    /// </summary>
    private void UpdateTimeString(DateTimeOffset second)
    {
        CurrentTimeOrCountdownString = TimeStringFormatter.Format(
            second,
            _timeZone,
            Settings.Default.CountdownTo,
            Settings.Default.Format,
            Settings.Default.CountdownFormat,
            _culture);

        UpdateFlipClockView(second);
    }

    private void UpdateFlipClockView(DateTimeOffset second)
    {
        if (!Settings.Default.FlipClockMode)
            return;

        var display = FlipClockState.FromDateTime(
            second,
            _timeZone,
            Settings.Default.FlipClockUse12Hour,
            Settings.Default.FlipClockShowSeconds,
            Settings.Default.FlipClockShowDate,
            _culture);

        void Apply() => FlipView.Update(
            display,
            Settings.Default.OuterColor,
            Settings.Default.TextColor,
            IsAlarmFlashing,
            FontFamily,
            FontWeight);

        if (Dispatcher.CheckAccess())
            Apply();
        else
            Dispatcher.BeginInvoke(Apply);
    }

    private void Window_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && IsAlarmRinging)
        {
            SilenceAlarm();
            e.Handled = true;
            return;
        }

        // Drag an edge or corner to resize, or drag the body to move it.
        if (e.ChangedButton == MouseButton.Left && Settings.Default.DragToMove && !Settings.Default.DockedOnTaskbar && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            var edge = EdgeResizer.HitTestEdge(e.GetPosition(this), new Size(ActualWidth, ActualHeight));
            if (edge != ResizeEdge.None)
            {
                _resizeEdge = edge;
                _resizeStartScreenPoint = PointToScreen(e.GetPosition(this));
                _resizeStartHeight = Settings.Default.Height;
                _resizeStartWidth = ActualWidth;
                _resizeStartLeft = Left;
                _resizeStartTop = Top;
                _resizeStartRight = Left + ActualWidth;
                _resizeStartBottom = Top + ActualHeight;

                PixelShifter?.ClearShift(this);
                _systemClockTimer.Stop();
                CaptureMouse();
                e.Handled = true;
                return;
            }

            // Pause time updates to maintain placement.
            PixelShifter?.ClearShift(this);
            _systemClockTimer.Stop();

            var restoreAcrylic = Settings.Default.AcrylicEnabled && Settings.Default.BackgroundEnabled;
            if (restoreAcrylic)
                ApplyBackdrop(dragging: true);

            DragMove();

            if (restoreAcrylic)
                ApplyBackdrop(dragging: false);

            PixelShifter?.UpdateBasePosition(this);
            Settings.Default.Placement = this.GetPlacement();
            UpdateTimeString();

            _systemClockTimer.Start();
        }
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeEdge != ResizeEdge.None && IsMouseCaptured)
        {
            var currentScreen = PointToScreen(e.GetPosition(this));
            var dpi = VisualTreeHelper.GetDpi(this);
            var delta = new Vector(
                (currentScreen.X - _resizeStartScreenPoint.X) / Math.Max(1d, dpi.DpiScaleX),
                (currentScreen.Y - _resizeStartScreenPoint.Y) / Math.Max(1d, dpi.DpiScaleY));

            var newHeight = EdgeResizer.ComputeResizedHeight(_resizeStartHeight, _resizeEdge, delta, _resizeStartWidth);
            if (newHeight != Settings.Default.Height)
            {
                Settings.Default.Height = newHeight;
                UpdateLayout();

                if (_resizeEdge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
                    Left = _resizeStartRight - ActualWidth;

                if (_resizeEdge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
                    Top = _resizeStartBottom - ActualHeight;
            }

            return;
        }

        if (Settings.Default.DragToMove && !Settings.Default.DockedOnTaskbar && !Settings.Default.ClickThrough)
        {
            var edge = EdgeResizer.HitTestEdge(e.GetPosition(this), new Size(ActualWidth, ActualHeight));
            Cursor = EdgeResizer.GetCursor(edge);
        }
        else
        {
            Cursor = null;
        }
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_resizeEdge != ResizeEdge.None && IsMouseCaptured)
        {
            ReleaseMouseCapture();
            FinishEdgeResize();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_resizeEdge != ResizeEdge.None)
            FinishEdgeResize();
    }

    private void FinishEdgeResize()
    {
        _resizeEdge = ResizeEdge.None;
        Cursor = null;
        PixelShifter?.UpdateBasePosition(this);
        Settings.Default.Placement = this.GetPlacement();
        UpdateTimeString();
        _systemClockTimer.Start();
    }

    private void Window_MouseEnter(object sender, MouseEventArgs e) => UpdateHoverControlsVisibility();

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_resizeEdge == ResizeEdge.None)
            Cursor = null;

        UpdateHoverControlsVisibility();
    }

    private void PinHoverButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Settings.Default.Topmost = !Settings.Default.Topmost;
    }

    private void BellHoverButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (IsAlarmRinging)
            SilenceAlarm();
        else
            Settings.Default.AlarmEnabled = !Settings.Default.AlarmEnabled;
    }

    private void UpdateHoverControlsVisibility()
    {
        var show = (IsMouseOver || IsAlarmRinging) &&
                   Settings.Default.Height >= 36 &&
                   !Settings.Default.ClickThrough &&
                   !Settings.Default.DockedOnTaskbar;

        HoverControlsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        PinHoverButton.Foreground = new SolidColorBrush(Settings.Default.Topmost
            ? Color.FromRgb(0xF5, 0xA6, 0x23)
            : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
        PinHoverButton.ToolTip = Settings.Default.Topmost ? "Siempre encima: activado" : "Siempre encima: desactivado";

        BellHoverButton.Foreground = new SolidColorBrush(IsAlarmRinging
            ? Color.FromRgb(0xFF, 0x3B, 0x2F)
            : Settings.Default.AlarmEnabled
                ? Color.FromRgb(0xF5, 0xA6, 0x23)
                : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
        BellHoverButton.ToolTip = IsAlarmRinging
            ? "Silenciar alarma"
            : Settings.Default.AlarmEnabled
                ? $"Alarma: {DailyAlarm.FormatTime(Settings.Default.AlarmHour, Settings.Default.AlarmMinute)}"
                : "Activar alarma diaria";
    }

    private void ProcessDailyAlarm(DateTimeOffset second)
    {
        var state = _dailyAlarm.Tick(second, _timeZone, Settings.Default.AlarmEnabled, Settings.Default.AlarmHour, Settings.Default.AlarmMinute);
        if (state == AlarmTickState.Idle)
            return;

        if (state is AlarmTickState.Started or AlarmTickState.Ringing && second.Second % 2 == 0)
            PlayAlarmBeep();

        Dispatcher.BeginInvoke(new Action(() =>
        {
            IsAlarmRinging = _dailyAlarm.IsRinging;
            IsAlarmFlashing = _dailyAlarm.FlashOn;
            UpdateHoverControlsVisibility();
            UpdateFlipClockView(second);
        }));
    }

    private void SilenceAlarm()
    {
        _dailyAlarm.Silence();
        _audioPlayer.Stop();
        IsAlarmRinging = false;
        IsAlarmFlashing = false;
        UpdateHoverControlsVisibility();
        UpdateFlipClockView(App.NtpTimeService.GetCurrentTime().TruncateToSecond());
    }

    private void PlayAlarmBeep()
    {
        if (AlertAudioPlayer.TryBuildAudioUri(Settings.Default.WavFilePath, out _))
        {
            _audioPlayer.Play(Settings.Default.WavFilePath, Settings.Default.SoundVolume, Settings.Default.SoundMaxDurationSeconds);
            return;
        }

        SystemSounds.Exclamation.Play();
    }

    private void ToggleTaskbarDock()
    {
        if (Settings.Default.DockedOnTaskbar)
            UndockFromTaskbar();
        else
            DockToTaskbar();
    }

    private void DockToTaskbar()
    {
        if (!TaskbarDocker.TryGetTaskbarRect(this, out var taskbarRect))
            return;

        Settings.Default.PreTaskbarHeight = Settings.Default.Height;
        Settings.Default.PreTaskbarPlacement = this.GetPlacement();
        Settings.Default.Topmost = true;
        Settings.Default.DockedOnTaskbar = true;
        Settings.Default.Height = TaskbarDocker.ComputeCompactHeight(taskbarRect.Height);

        UpdateLayout();
        var target = TaskbarDocker.ComputeTaskbarClockRect(taskbarRect, new Size(ActualWidth, ActualHeight));
        Left = target.Left;
        Top = target.Top;
    }

    private void UndockFromTaskbar()
    {
        Settings.Default.DockedOnTaskbar = false;

        if (Settings.Default.PreTaskbarHeight > 0)
        {
            Settings.Default.Height = Settings.Default.PreTaskbarHeight;
            Settings.Default.PreTaskbarHeight = 0;
        }

        UpdateLayout();

        if (!Settings.Default.PreTaskbarPlacement.Equals(default(WindowPlacement)))
        {
            this.RestorePlacement(Settings.Default.PreTaskbarPlacement);
            Settings.Default.PreTaskbarPlacement = default;
        }

        PixelShifter?.UpdateBasePosition(this);
    }

    private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        CopyToClipboard();
    }

    private void Window_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Resize the window when scrolling if the Ctrl key is pressed.
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            // A fraction of a notch on its own rounds back to the same height, so touchpads only resize once they add up to a notch.
            var notches = _wheelNotches.Add(e.Delta);
            if (notches != 0)
                Settings.Default.Height = HeightScaleConverter.ScaleHeight(Settings.Default.Height, notches);
        }
    }

    private void Window_SourceInitialized(object sender, EventArgs e)
    {
        // Apply the window styles before restoring the placement, because Windows reads it in screen coordinates for tool windows (Hide from Alt+Tab) but relative to the work area otherwise, so restoring it first moves the clock down by the height of a top taskbar on every start.
        ApplyWindowVisibilitySettings();
        this.RestorePlacement(Settings.Default.Placement);
        PixelShifter?.UpdateBasePosition(this);
        this.SnapWhileDragging();
        UpdateDesktopPinner();

        // Apply click-through setting.
        this.SetClickThrough(Settings.Default.ClickThrough);
        ApplyBackdrop();
        UpdateHoverControlsVisibility();

        if (Settings.Default.DockedOnTaskbar && TaskbarDocker.TryGetTaskbarRect(this, out var taskbarRect))
        {
            UpdateLayout();
            var docked = TaskbarDocker.ComputeTaskbarClockRect(taskbarRect, new Size(ActualWidth, ActualHeight));
            Left = docked.Left;
            Top = docked.Top;
        }

        UpdateTimeString();
        _systemClockTimer.Start();

        // Start listening for size changes to keep the window right-aligned.
        SizeChanged += Window_SizeChanged;

        if (Settings.Default.StartHidden)
        {
            _toldHowToShow = true;
            TryShowNotification(Loc.Get("StartHiddenTitle"), Loc.Get("StartHiddenMessage"));
            this.HideFromScreen();
            ApplyWindowVisibilitySettings();
        }

        // Show the window now that it's finished loading.
        // This was mainly done to stop the StartHidden option from flashing the window briefly.
        Opacity = 1;
    }

    private void Window_ContentRendered(object sender, EventArgs e)
    {
        // Make sure the user is aware that their changes will not be saved.
        if (!Settings.CanBeSaved)
        {
            MessageBox.Show(this,
                Loc.Get("CantSaveSettingsMessage"),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else if (App.MainFileInfo.IsInTempFolder())
        {
            // Settings saved next to a copy opened straight from a zip are gone by the next start, since Windows makes a new copy each time.
            MessageBox.Show(this,
                Loc.Get("RunningFromTempFolderMessage"),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        // Close Settings first, which commits a value still being typed, like a countdown target, so it's in the save below. Exiting closes it anyway, but only after this save.
        foreach (var settingsWindow in Application.Current.Windows.OfType<SettingsWindow>().ToList())
            settingsWindow.Close();

        // Save the last text and the placement to preserve dimensions and position of the clock.
        PixelShifter?.RestoreBasePosition(this);
        Settings.Default.LastDisplay = CurrentTimeOrCountdownString;
        Settings.Default.Placement = this.GetPlacement();

        if (Settings.CanBeSaved)
            Settings.Default.Save();

        _trayIcon.Dispose();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Adjust the window position for right-alignment.
        if (e.WidthChanged && Settings.Default.RightAligned)
        {
            var widthChange = e.NewSize.Width - e.PreviousSize.Width;
            Left -= widthChange;
            PixelShifter?.AdjustForRightAlignedWidthChange(widthChange);
        }
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        UpdateTimeString();

        ApplyWindowVisibilitySettings();
    }

    private void ApplyBackdrop(bool dragging = false)
    {
        WindowBackdrop.ApplyAcrylic(
            this,
            Settings.Default.AcrylicEnabled && Settings.Default.BackgroundEnabled,
            Settings.Default.OuterColor,
            Settings.Default.BackgroundOpacity,
            Settings.Default.BackgroundCornerRadius,
            dragging);
    }

    private void ApplyWindowVisibilitySettings()
    {
        this.ApplyWindowVisibility(Settings.Default.ShowInTaskbar, Settings.Default.HideFromAltTab);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        // Shift is allowed because "+" needs it on many keyboards, like Ctrl+Shift+= on US layouts.
        if (Keyboard.Modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (e.Key)
            {
                case Key.OemMinus:
                case Key.Subtract:
                    Settings.Default.Height = HeightScaleConverter.ScaleHeight(Settings.Default.Height, -1);
                    break;
                case Key.OemPlus:
                case Key.Add:
                    Settings.Default.Height = HeightScaleConverter.ScaleHeight(Settings.Default.Height, 1);
                    break;
            }
        }
        else if (Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            NudgeWindow(e);
        }
    }

    /// <summary>
    /// Moves the clock with the arrow keys as a precise, mouse-free alternative to dragging.
    /// </summary>
    private void NudgeWindow(KeyEventArgs e)
    {
        // The keyboard respects the same lock as the mouse.
        if (!Settings.Default.DragToMove)
            return;

        var nudge = WindowUtil.GetKeyboardNudge(e.Key, Keyboard.Modifiers);
        if (nudge == default)
            return;

        // Unlike a drag, which stops where the mouse can go, holding an arrow key could move the clock out of reach, so keep part of it on screen.
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var onScreen = Rect.Intersect(screens, new Rect(Left + nudge.X, Top + nudge.Y, ActualWidth, ActualHeight));
        if (onScreen.IsEmpty || onScreen.Width < 16 || onScreen.Height < 16)
        {
            e.Handled = true;
            return;
        }

        PixelShifter?.ClearShift(this);
        Left += nudge.X;
        Top += nudge.Y;

        PixelShifter?.UpdateBasePosition(this);
        Settings.Default.Placement = this.GetPlacement();
        e.Handled = true;
    }

    /// <summary>
    /// Shows a tray notification when the tray icon can, since a missing icon, like while Explorer restarts, shouldn't take the clock down with it.
    /// </summary>
    private void TryShowNotification(string title, string message)
    {
        try
        {
            _trayIcon?.ShowNotification(title, message);
        }
        catch
        {
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            TryShowNotification(Loc.Get("OpenLinkFailedTitle"), url);
        }
    }
}
