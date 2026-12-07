using System.IO;
using FlipClock;

namespace AuDesktopClock.Tests;

/// <summary>
/// The settings file is the only thing the clock owns on disk: these pin down what happens when it is written
/// (never half a file, never once per slider tick) and when it cannot be read back.
/// </summary>
public sealed class SettingsPersistenceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"audesktopclock-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly string _originalPath = Settings.FilePath;
    private readonly TimeSpan _originalDelay = Settings.SaveDelay;

    public SettingsPersistenceTests()
    {
        Directory.CreateDirectory(_folder);
        _path = Path.Combine(_folder, "settings.json");
        Settings.FilePath = _path;
        Settings.SaveDelay = TimeSpan.FromSeconds(30); // only a test that shortens it sees a write happen
    }

    public void Dispose()
    {
        Settings.FilePath = _originalPath;
        Settings.SaveDelay = _originalDelay;
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public void Save_WritesTheWholeFileAndReplacesThePreviousOne()
    {
        var settings = new Settings { Scale = 1.25, WeatherCity = "Caracas" };
        settings.Save();

        Assert.True(File.Exists(_path));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
        Assert.Equal(1.25, Settings.Load().Scale);
        Assert.Equal("Caracas", Settings.Load().WeatherCity);

        settings.Scale = 0.5;
        settings.Save();

        Assert.Equal(0.5, Settings.Load().Scale);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void SaveSoon_LeavesTheDiskAloneWhileTheValueIsStillChanging()
    {
        var settings = new Settings { Scale = 1.25 };
        settings.SaveSoon();

        // A drag asks on every pixel; the file must wait until the value settles.
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public async Task SaveSoon_WritesTheLastStateWithoutBeingAskedAgain()
    {
        Settings.SaveDelay = TimeSpan.FromMilliseconds(50);
        var settings = new Settings { Scale = 1.25 };
        settings.SaveSoon();
        settings.Scale = 1.75;
        settings.SaveSoon();

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!File.Exists(_path) && DateTime.UtcNow < deadline)
            await Task.Delay(25);

        Assert.True(File.Exists(_path), "the deferred save never reached the disk");
        Assert.Equal(1.75, Settings.Load().Scale);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Flush_WritesADeferredSaveAtOnce()
    {
        var settings = new Settings { Scale = 1.5 };
        settings.SaveSoon();
        settings.Flush();

        Assert.True(File.Exists(_path));
        Assert.Equal(1.5, Settings.Load().Scale);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Load_UnreadableFile_StartsWithDefaults()
    {
        // A file cut in the middle by an older version, or by a machine switched off while it was being written.
        File.WriteAllText(_path, "{ \"Scale\": 1.25, \"Topmost\": false");

        var loaded = Settings.Load();

        Assert.Equal(Settings.DefaultScale, loaded.Scale);
        Assert.True(loaded.Topmost);
    }
}
