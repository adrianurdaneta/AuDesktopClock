using System;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopClock.Tests;

public class NtpTimeServiceTests
{
    [Fact]
    public void ParseNtpTimestamp_ParsesEpochAndFractionCorrectly()
    {
        // 1970-01-01T00:00:00Z is 2,208,988,800 seconds after 1900-01-01T00:00:00Z.
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0, 4), 2208988800u);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4, 4), 0x80000000u); // +0.5s

        var parsed = NtpTimeService.ParseNtpTimestamp(bytes);

        Assert.Equal(new DateTimeOffset(1970, 1, 1, 0, 0, 0, 500, TimeSpan.Zero), parsed);
    }

    [Theory]
    [InlineData(0, 1000, 1000, 0, 1000)] // Server is 1s ahead, 0ms delay -> +1000ms
    [InlineData(1000, 500, 520, 1020, -500)] // Server is 500ms behind, 20ms server processing, 0ms delay -> -500ms
    [InlineData(1000, 1150, 1170, 1120, 100)] // Asymmetric delay: ((1150-1000)+(1170-1120))/2 = +100ms
    public void ComputeClockOffset_ReturnsExpectedOffset(long t1Ms, long t2Ms, long t3Ms, long t4Ms, long expectedOffsetMs)
    {
        var baseTime = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        var offset = NtpTimeService.ComputeClockOffset(
            baseTime.AddMilliseconds(t1Ms),
            baseTime.AddMilliseconds(t2Ms),
            baseTime.AddMilliseconds(t3Ms),
            baseTime.AddMilliseconds(t4Ms));

        Assert.Equal(TimeSpan.FromMilliseconds(expectedOffsetMs), offset);
    }

    [Theory]
    [InlineData(null, "pool.ntp.org", 123)]
    [InlineData("   ", "pool.ntp.org", 123)]
    [InlineData("time.windows.com", "time.windows.com", 123)]
    [InlineData("time.nist.gov:1234", "time.nist.gov", 1234)]
    [InlineData("time.nist.gov:99999", "time.nist.gov:99999", 123)]
    public void ParseHostAndPort_ParsesExpectedHostAndPort(string input, string expectedHost, int expectedPort)
    {
        var (host, port) = NtpTimeService.ParseHostAndPort(input);

        Assert.Equal(expectedHost, host);
        Assert.Equal(expectedPort, port);
    }

    [Fact]
    public void DisabledNtp_DoesNotQueryAndUsesSystemTime()
    {
        var called = false;
        var systemNow = new DateTimeOffset(2026, 12, 1, 22, 0, 0, TimeSpan.Zero);
        using var service = new NtpTimeService(
            (_, _) =>
            {
                called = true;
                return Task.FromResult(TimeSpan.FromSeconds(5));
            },
            () => systemNow);

        service.Configure(false, "pool.ntp.org");

        Assert.False(called);
        Assert.Equal(NtpSyncState.Disabled, service.State);
        Assert.False(service.IsUsingNtp);
        Assert.Equal(TimeSpan.Zero, service.CurrentOffset);
        Assert.Equal(systemNow, service.GetCurrentTime());
    }

    [Fact]
    public async Task EnabledNtp_AppliesOffsetWhenSyncSucceeds()
    {
        var systemNow = new DateTimeOffset(2026, 12, 1, 22, 0, 0, TimeSpan.Zero);
        var expectedOffset = TimeSpan.FromSeconds(4);
        using var synced = new ManualResetEventSlim();

        using var service = new NtpTimeService(
            (_, _) => Task.FromResult(expectedOffset),
            () => systemNow);

        service.StateChanged += (_, _) =>
        {
            if (service.State == NtpSyncState.Synced)
                synced.Set();
        };

        service.Configure(true, "time.cloudflare.com");
        Assert.True(synced.Wait(TimeSpan.FromSeconds(5)));

        Assert.Equal(NtpSyncState.Synced, service.State);
        Assert.True(service.IsUsingNtp);
        Assert.Equal(expectedOffset, service.CurrentOffset);
        Assert.Equal(systemNow + expectedOffset, service.GetCurrentTime());

        // Disabling resets back to system time.
        service.Configure(false, "time.cloudflare.com");
        Assert.Equal(NtpSyncState.Disabled, service.State);
        Assert.False(service.IsUsingNtp);
        Assert.Equal(TimeSpan.Zero, service.CurrentOffset);
        Assert.Equal(systemNow, service.GetCurrentTime());

        await Task.CompletedTask;
    }

    [Fact]
    public async Task EnabledNtp_FallsBackToSystemTimeWhenQueryFails()
    {
        var systemNow = new DateTimeOffset(2026, 12, 1, 22, 0, 0, TimeSpan.Zero);
        var shouldFail = false;

        using var service = new NtpTimeService(
            (_, _) => shouldFail
                ? Task.FromException<TimeSpan>(new SocketException((int)SocketError.TimedOut))
                : Task.FromResult(TimeSpan.FromSeconds(10)),
            () => systemNow);

        service.Configure(true, "pool.ntp.org");
        await service.SyncNowAsync();
        Assert.Equal(NtpSyncState.Synced, service.State);
        Assert.Equal(systemNow.AddSeconds(10), service.GetCurrentTime());

        // Subsequent failure must drop stale offset and fall back to system time.
        shouldFail = true;
        await service.SyncNowAsync();

        Assert.Equal(NtpSyncState.FallbackToSystem, service.State);
        Assert.False(service.IsUsingNtp);
        Assert.Equal(TimeSpan.Zero, service.CurrentOffset);
        Assert.Equal(systemNow, service.GetCurrentTime());
    }

    [Fact]
    public void Configure_ReturnsImmediatelyEvenWhenQueryBlocksSynchronously()
    {
        using var gate = new ManualResetEventSlim();
        using var service = new NtpTimeService(
            (_, _) =>
            {
                Thread.Sleep(500);
                gate.Set();
                return Task.FromResult(TimeSpan.Zero);
            });

        var sw = System.Diagnostics.Stopwatch.StartNew();
        service.Configure(true, "pool.ntp.org");
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 200, $"Configure took {sw.ElapsedMilliseconds}ms and blocked the caller.");
        Assert.True(gate.Wait(TimeSpan.FromSeconds(5)));
    }
}
