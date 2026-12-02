using System;
using System.IO;

namespace DesktopClock.Tests;

public class AlertAudioPlayerTests
{
    [Theory]
    [InlineData(-0.5, 0d)]
    [InlineData(0d, 0d)]
    [InlineData(0.45, 0.45)]
    [InlineData(1.5, 1d)]
    public void ClampVolume_ClampsBetweenZeroAndOne(double input, double expected)
    {
        Assert.Equal(expected, AlertAudioPlayer.ClampVolume(input));
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(45, 45)]
    [InlineData(999, 300)]
    public void ClampMaxDurationSeconds_ClampsBetweenZeroAnd300(int input, int expected)
    {
        Assert.Equal(expected, AlertAudioPlayer.ClampMaxDurationSeconds(input));
    }

    [Fact]
    public void TryBuildAudioUri_RejectsEmptyAndMissingFiles()
    {
        Assert.False(AlertAudioPlayer.TryBuildAudioUri(null, out _));
        Assert.False(AlertAudioPlayer.TryBuildAudioUri("   ", out _));
        Assert.False(AlertAudioPlayer.TryBuildAudioUri(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.mp3"), out _));
    }

    [Fact]
    public void TryBuildAudioUri_AcceptsQuotedExistingFile()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"alert-test-{Guid.NewGuid():N}.mp3");
        File.WriteAllBytes(tempFile, [0x01, 0x02]);

        try
        {
            Assert.True(AlertAudioPlayer.TryBuildAudioUri($"\"{tempFile}\"", out var uri));
            Assert.True(uri.IsAbsoluteUri);
            Assert.Equal(new Uri(tempFile, UriKind.Absolute), uri);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }
}
