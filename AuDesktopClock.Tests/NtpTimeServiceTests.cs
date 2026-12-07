using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;

namespace AuDesktopClock.Tests;

public class NtpTimeServiceTests
{
    [Fact]
    public void ParseNtpTimestamp_ParsesEpochAndFractionCorrectly()
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0, 4), 2208988800u);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4, 4), 0x80000000u);

        var parsed = FlipClock.NtpTimeService.ParseNtpTimestamp(bytes);

        Assert.Equal(new DateTimeOffset(1970, 1, 1, 0, 0, 0, 500, TimeSpan.Zero), parsed);
    }

    [Fact]
    public void ParseNtpTimestamp_LastSecondOfEraZero_StaysBeforeTheWrap()
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0, 4), 0xFFFFFFFFu);

        var parsed = FlipClock.NtpTimeService.ParseNtpTimestamp(bytes);

        Assert.Equal(new DateTimeOffset(2036, 2, 7, 6, 28, 15, TimeSpan.Zero), parsed);
    }

    [Fact]
    public void ParseNtpTimestamp_FirstSecondOfEraOne_DoesNotFallBackTo1900()
    {
        var bytes = new byte[8];

        var parsed = FlipClock.NtpTimeService.ParseNtpTimestamp(bytes);

        Assert.Equal(new DateTimeOffset(2036, 2, 7, 6, 28, 16, TimeSpan.Zero), parsed);
    }

    [Fact]
    public void ParseNtpTimestamp_EraOneKeepsTheYearsContinuousAcrossTheWrap()
    {
        // One second before the wrap and one second after it must describe neighbouring instants, not a
        // 136-year jump: this is what a clock reading a server across 2036-02-07 would otherwise apply.
        var before = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(before.AsSpan(0, 4), 0xFFFFFFFFu);
        var after = new byte[8];

        var gap = FlipClock.NtpTimeService.ParseNtpTimestamp(after)
            - FlipClock.NtpTimeService.ParseNtpTimestamp(before);

        Assert.Equal(TimeSpan.FromSeconds(1), gap);
    }

    [Theory]
    [InlineData(0, 1000, 1000, 0, 1000)]
    [InlineData(1000, 500, 520, 1020, -500)]
    [InlineData(1000, 1150, 1170, 1120, 100)]
    public void ComputeClockOffset_ReturnsExpectedOffset(long t1Ms, long t2Ms, long t3Ms, long t4Ms, long expectedOffsetMs)
    {
        var baseTime = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        var offset = FlipClock.NtpTimeService.ComputeClockOffset(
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
    public void ParseHostAndPort_ParsesExpectedHostAndPort(string? input, string expectedHost, int expectedPort)
    {
        var (host, port) = FlipClock.NtpTimeService.ParseHostAndPort(input);

        Assert.Equal(expectedHost, host);
        Assert.Equal(expectedPort, port);
    }

    [Fact]
    public void DisabledNtp_DoesNotQueryAndUsesSystemTime()
    {
        var called = false;
        var systemNow = new DateTimeOffset(2026, 12, 1, 22, 0, 0, TimeSpan.Zero);
        using var service = new FlipClock.NtpTimeService(
            (_, _) =>
            {
                called = true;
                return Task.FromResult(TimeSpan.FromSeconds(5));
            },
            () => systemNow);

        service.Configure(false, "pool.ntp.org");

        Assert.False(called);
        Assert.Equal(FlipClock.NtpSyncState.Disabled, service.State);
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

        using var service = new FlipClock.NtpTimeService(
            (_, _) => Task.FromResult(expectedOffset),
            () => systemNow);

        service.StateChanged += (_, _) =>
        {
            if (service.State == FlipClock.NtpSyncState.Synced)
                synced.Set();
        };

        service.Configure(true, "time.cloudflare.com");
        Assert.True(synced.Wait(TimeSpan.FromSeconds(5)));

        Assert.Equal(FlipClock.NtpSyncState.Synced, service.State);
        Assert.True(service.IsUsingNtp);
        Assert.Equal(expectedOffset, service.CurrentOffset);
        Assert.Equal(systemNow + expectedOffset, service.GetCurrentTime());

        service.Configure(false, "time.cloudflare.com");
        Assert.Equal(FlipClock.NtpSyncState.Disabled, service.State);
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

        using var service = new FlipClock.NtpTimeService(
            (_, _) => shouldFail
                ? Task.FromException<TimeSpan>(new SocketException((int)SocketError.TimedOut))
                : Task.FromResult(TimeSpan.FromSeconds(10)),
            () => systemNow);

        service.Configure(true, "pool.ntp.org");
        await service.SyncNowAsync();
        Assert.Equal(FlipClock.NtpSyncState.Synced, service.State);
        Assert.Equal(systemNow.AddSeconds(10), service.GetCurrentTime());

        shouldFail = true;
        await service.SyncNowAsync();

        Assert.Equal(FlipClock.NtpSyncState.FallbackToSystem, service.State);
        Assert.False(service.IsUsingNtp);
        Assert.Equal(TimeSpan.Zero, service.CurrentOffset);
        Assert.Equal(systemNow, service.GetCurrentTime());
    }

    [Fact]
    public void Configure_ReturnsImmediatelyEvenWhenQueryBlocksSynchronously()
    {
        using var gate = new ManualResetEventSlim();
        using var service = new FlipClock.NtpTimeService(
            (_, _) =>
            {
                Thread.Sleep(500);
                gate.Set();
                return Task.FromResult(TimeSpan.Zero);
            });

        var sw = Stopwatch.StartNew();
        service.Configure(true, "pool.ntp.org");
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 200, $"Configure took {sw.ElapsedMilliseconds}ms.");
        Assert.True(gate.Wait(TimeSpan.FromSeconds(5)));
    }
}
