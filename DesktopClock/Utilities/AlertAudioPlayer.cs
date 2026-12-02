using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopClock;

/// <summary>
/// Plays WAV/MP3/M4A/WMA alert audio with independent volume control and optional max duration.
/// </summary>
public sealed class AlertAudioPlayer : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private MediaPlayer _player;
    private DispatcherTimer _stopTimer;
    private Uri _loadedUri;
    private Action _onFailed;
    private bool _disposed;

    public AlertAudioPlayer(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public static double ClampVolume(double volume) => Math.Clamp(volume, 0d, 1d);

    public static int ClampMaxDurationSeconds(int seconds) => Math.Clamp(seconds, 0, 300);

    public static bool TryBuildAudioUri(string path, out Uri uri)
    {
        uri = null;
        var unquoted = FileUtil.UnquotePath(path);
        if (string.IsNullOrWhiteSpace(unquoted) || !File.Exists(unquoted))
            return false;

        try
        {
            uri = new Uri(Path.GetFullPath(unquoted), UriKind.Absolute);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Play(string path, double volume, int maxDurationSeconds, Action onFailed = null)
    {
        if (!TryBuildAudioUri(path, out var uri))
        {
            onFailed?.Invoke();
            return;
        }

        var clampedVolume = ClampVolume(volume);
        var clampedDuration = ClampMaxDurationSeconds(maxDurationSeconds);

        RunOnDispatcher(() =>
        {
            if (_disposed)
                return;

            _onFailed = onFailed;
            EnsurePlayer();

            if (!Equals(_loadedUri, uri))
            {
                _player.Open(uri);
                _loadedUri = uri;
            }

            _player.Volume = clampedVolume;
            _player.Position = TimeSpan.Zero;
            _player.Play();

            if (clampedDuration > 0)
            {
                _stopTimer ??= new DispatcherTimer(DispatcherPriority.Normal, _dispatcher);
                _stopTimer.Stop();
                _stopTimer.Interval = TimeSpan.FromSeconds(clampedDuration);
                _stopTimer.Tick -= StopTimer_Tick;
                _stopTimer.Tick += StopTimer_Tick;
                _stopTimer.Start();
            }
            else
            {
                _stopTimer?.Stop();
            }
        });
    }

    public void SetVolume(double volume)
    {
        var clamped = ClampVolume(volume);
        RunOnDispatcher(() =>
        {
            if (_disposed || _player == null)
                return;

            _player.Volume = clamped;
        });
    }

    public void Stop()
    {
        RunOnDispatcher(() =>
        {
            _stopTimer?.Stop();
            _player?.Stop();
        });
    }

    public void Reset()
    {
        RunOnDispatcher(() =>
        {
            _stopTimer?.Stop();
            _player?.Stop();
            _player?.Close();
            _loadedUri = null;
        });
    }

    public void Dispose()
    {
        RunOnDispatcher(() =>
        {
            if (_disposed)
                return;

            _disposed = true;
            _stopTimer?.Stop();
            if (_player != null)
            {
                _player.MediaFailed -= Player_MediaFailed;
                _player.Close();
                _player = null;
            }
            _loadedUri = null;
        });
    }

    private void EnsurePlayer()
    {
        if (_player != null)
            return;

        _player = new MediaPlayer();
        _player.MediaFailed += Player_MediaFailed;
    }

    private void Player_MediaFailed(object sender, ExceptionEventArgs e)
    {
        _stopTimer?.Stop();
        _onFailed?.Invoke();
    }

    private void StopTimer_Tick(object sender, EventArgs e)
    {
        _stopTimer?.Stop();
        _player?.Stop();
    }

    private void RunOnDispatcher(Action action)
    {
        if (_dispatcher.CheckAccess())
            action();
        else
            _dispatcher.BeginInvoke(action);
    }
}
