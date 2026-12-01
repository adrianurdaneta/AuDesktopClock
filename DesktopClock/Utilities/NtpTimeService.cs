using System;
using System.Buffers.Binary;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopClock;

/// <summary>
/// Synchronization state for <see cref="NtpTimeService"/>.
/// </summary>
public enum NtpSyncState
{
    Disabled,
    Syncing,
    Synced,
    FallbackToSystem,
}

/// <summary>
/// Periodically queries an SNTPv4 server to track the clock offset from local system time,
/// falling back seamlessly to system time when disabled or unreachable.
/// </summary>
public sealed class NtpTimeService : IDisposable
{
    public const string DefaultServer = "pool.ntp.org";
    public const int DefaultPort = 123;

    private static readonly DateTimeOffset NtpEpoch = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan SyncTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ResyncInterval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(2);

    private readonly Func<string, CancellationToken, Task<TimeSpan>> _queryOffsetAsync;
    private readonly Func<DateTimeOffset> _systemNowProvider;
    private readonly object _lock = new();
    private readonly Timer _resyncTimer;

    private CancellationTokenSource _syncCts;
    private int _generation;
    private bool _disposed;

    public NtpTimeService(
        Func<string, CancellationToken, Task<TimeSpan>> queryOffsetAsync = null,
        Func<DateTimeOffset> systemNowProvider = null)
    {
        _queryOffsetAsync = queryOffsetAsync ?? QueryNtpOffsetAsync;
        _systemNowProvider = systemNowProvider ?? (() => DateTimeOffset.Now);
        _resyncTimer = new Timer(_ => _ = SyncNowAsync());
    }

    public bool UseNtp { get; private set; }
    public string Server { get; private set; } = DefaultServer;
    public NtpSyncState State { get; private set; } = NtpSyncState.Disabled;
    public bool IsUsingNtp => State == NtpSyncState.Synced;
    public TimeSpan CurrentOffset { get; private set; } = TimeSpan.Zero;
    public DateTimeOffset? LastSyncUtc { get; private set; }
    public string LastError { get; private set; }

    public event EventHandler StateChanged;

    /// <summary>
    /// Returns the current time, applying the NTP offset when synced, or system time otherwise.
    /// </summary>
    public DateTimeOffset GetCurrentTime()
    {
        TimeSpan offset;
        lock (_lock)
            offset = CurrentOffset;

        return _systemNowProvider() + offset;
    }

    /// <summary>
    /// Updates NTP configuration and immediately disables or triggers a sync.
    /// </summary>
    public void Configure(bool useNtp, string server)
    {
        var normalizedServer = string.IsNullOrWhiteSpace(server) ? DefaultServer : server.Trim();

        lock (_lock)
        {
            if (_disposed)
                return;

            _generation++;
            CancelInFlightSyncLocked();

            UseNtp = useNtp;
            Server = normalizedServer;

            if (!useNtp)
            {
                _resyncTimer.Change(Timeout.Infinite, Timeout.Infinite);
                CurrentOffset = TimeSpan.Zero;
                LastError = null;
                State = NtpSyncState.Disabled;
            }
        }

        if (!useNtp)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        _ = SyncNowAsync();
    }

    /// <summary>
    /// Performs an immediate NTP sync if enabled, falling back to system time on failure.
    /// </summary>
    public async Task SyncNowAsync()
    {
        int generation;
        string server;
        CancellationTokenSource cts;

        lock (_lock)
        {
            if (_disposed || !UseNtp)
                return;

            CancelInFlightSyncLocked();
            _generation++;
            generation = _generation;
            server = Server;
            _syncCts = new CancellationTokenSource();
            cts = _syncCts;

            State = NtpSyncState.Syncing;
            LastError = null;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            var offset = await Task.Run(() => _queryOffsetAsync(server, cts.Token), cts.Token).ConfigureAwait(false);

            lock (_lock)
            {
                if (_disposed || !UseNtp || generation != _generation)
                    return;

                CurrentOffset = offset;
                LastSyncUtc = DateTimeOffset.UtcNow;
                LastError = null;
                State = NtpSyncState.Synced;
                _resyncTimer.Change(ResyncInterval, Timeout.InfiniteTimeSpan);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                if (_disposed || !UseNtp || generation != _generation)
                    return;

                CurrentOffset = TimeSpan.Zero;
                LastError = ex.Message;
                State = NtpSyncState.FallbackToSystem;
                _resyncTimer.Change(RetryInterval, Timeout.InfiniteTimeSpan);
            }
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;
            _generation++;
            CancelInFlightSyncLocked();
        }

        _resyncTimer.Dispose();
    }

    private void CancelInFlightSyncLocked()
    {
        if (_syncCts == null)
            return;

        try
        {
            _syncCts.Cancel();
        }
        catch
        {
        }

        _syncCts.Dispose();
        _syncCts = null;
    }

    /// <summary>
    /// Parses a server string into a host and port, defaulting to <see cref="DefaultServer"/> and port 123.
    /// </summary>
    public static (string Host, int Port) ParseHostAndPort(string server)
    {
        if (string.IsNullOrWhiteSpace(server))
            return (DefaultServer, DefaultPort);

        var trimmed = server.Trim();
        var colonIndex = trimmed.LastIndexOf(':');
        if (colonIndex > 0 && colonIndex < trimmed.Length - 1)
        {
            var portPart = trimmed.Substring(colonIndex + 1);
            if (int.TryParse(portPart, out var port) && port is >= 1 and <= 65535)
                return (trimmed.Substring(0, colonIndex).Trim(), port);
        }

        return (trimmed, DefaultPort);
    }

    /// <summary>
    /// Parses a 64-bit big-endian NTP timestamp (32-bit seconds since 1900-01-01 + 32-bit fraction).
    /// </summary>
    public static DateTimeOffset ParseNtpTimestamp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8)
            throw new ArgumentException("NTP timestamp requires at least 8 bytes.", nameof(bytes));

        var intPart = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(0, 4));
        var fractPart = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(4, 4));
        var seconds = intPart + ((double)fractPart / 0x1_0000_0000L);
        return NtpEpoch.AddSeconds(seconds);
    }

    /// <summary>
    /// Computes the local clock offset using RFC 4330 round-trip compensation: ((t2 - t1) + (t3 - t4)) / 2.
    /// </summary>
    public static TimeSpan ComputeClockOffset(DateTimeOffset t1, DateTimeOffset t2, DateTimeOffset t3, DateTimeOffset t4) =>
        TimeSpan.FromTicks(((t2 - t1).Ticks + (t3 - t4).Ticks) / 2);

    /// <summary>
    /// Queries an SNTPv4 server over UDP port 123 (or custom port) and returns the offset relative to local system time.
    /// </summary>
    public static async Task<TimeSpan> QueryNtpOffsetAsync(string server, CancellationToken cancellationToken)
    {
        var (host, port) = ParseHostAndPort(server);

        var request = new byte[48];
        request[0] = 0x23; // LI = 0, VN = 4, Mode = 3 (client)

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(SyncTimeout);
        var token = timeoutCts.Token;

        var addresses = await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
        var ipAddress = Array.Find(addresses, a => a.AddressFamily == AddressFamily.InterNetwork)
            ?? addresses.FirstOrDefault()
            ?? throw new InvalidOperationException($"No IP address resolved for '{host}'.");

        using var udp = new UdpClient(ipAddress.AddressFamily);
        udp.Connect(ipAddress, port);

        var t1 = DateTimeOffset.UtcNow;
        await udp.SendAsync(request, token).ConfigureAwait(false);
        var response = await udp.ReceiveAsync(token).ConfigureAwait(false);
        var t4 = DateTimeOffset.UtcNow;

        var buffer = response.Buffer;
        if (buffer.Length < 48)
            throw new InvalidOperationException("Invalid NTP response length.");

        // Stratum 0 indicates a kiss-o'-death or unsynchronized server.
        if (buffer[1] == 0)
            throw new InvalidOperationException("NTP server reported stratum 0.");

        var transmitSpan = buffer.AsSpan(40, 8);
        if (BinaryPrimitives.ReadUInt64BigEndian(transmitSpan) == 0)
            throw new InvalidOperationException("NTP server returned an empty transmit timestamp.");

        var t2 = ParseNtpTimestamp(buffer.AsSpan(32, 8));
        var t3 = ParseNtpTimestamp(transmitSpan);
        return ComputeClockOffset(t1, t2, t3, t4);
    }
}
