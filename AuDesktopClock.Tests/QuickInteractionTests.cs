using System.Text.Json;
using System.Windows;
using FlipClock;

namespace AuDesktopClock.Tests;

public class QuickInteractionTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Shift+H", Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, (uint)'H')]
    [InlineData("win+f5", Native.MOD_WIN, 0x74u)]
    [InlineData("Alt+0", Native.MOD_ALT, (uint)'0')]
    public void GlobalHotkeys_TryParse_ValidChords_Succeeds(string gesture, uint expectedMods, uint expectedVk)
    {
        Assert.True(GlobalHotkeys.TryParse(gesture, out uint mods, out uint vk));
        Assert.Equal(expectedMods, mods);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("H")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+UnknownKey")]
    public void GlobalHotkeys_TryParse_InvalidChords_ReturnsFalse(string? gesture)
    {
        Assert.False(GlobalHotkeys.TryParse(gesture, out _, out _));
    }

    [Fact]
    public void GlobalHotkeys_Normalize_CanonicalizesOrFallsBack()
    {
        Assert.Equal("Ctrl+Alt+Shift+H", GlobalHotkeys.Normalize(" shift + alt + ctrl + h ", GlobalHotkeys.DefaultOpenSettings));
        Assert.Equal(GlobalHotkeys.DefaultToggleClickThrough, GlobalHotkeys.Normalize("invalid", GlobalHotkeys.DefaultToggleClickThrough));
    }

    [Theory]
    [InlineData(SnapPosition.TopLeft, 12, 12)]
    [InlineData(SnapPosition.TopCenter, 810, 12)]
    [InlineData(SnapPosition.TopRight, 1608, 12)]
    [InlineData(SnapPosition.BottomLeft, 12, 878)]
    [InlineData(SnapPosition.BottomCenter, 810, 878)]
    [InlineData(SnapPosition.BottomRight, 1608, 878)]
    [InlineData(SnapPosition.Center, 810, 445)]
    public void ClockSnapHelper_ComputeSnapPoint_ReturnsExpectedCoordinates(SnapPosition pos, double expectedLeft, double expectedTop)
    {
        var workArea = new Rect(0, 0, 1920, 1040);
        var (left, top) = ClockSnapHelper.ComputeSnapPoint(pos, workArea, 300, 150, 12);

        Assert.Equal(expectedLeft, left);
        Assert.Equal(expectedTop, top);
    }

    [Fact]
    public void Settings_RoundTrip_PreservesQuickInteractionFields()
    {
        var original = new Settings
        {
            GlobalHotkeysEnabled = false,
            HotkeyToggleVisible = "Ctrl+Alt+H",
            HotkeyToggleClickThrough = "Ctrl+Alt+C",
            HotkeyOpenSettings = "Ctrl+Alt+S",
            HoverPeekEnabled = true,
            HoverPeekOpacity = 0.25,
            LastFreeLeft = 240.5,
            LastFreeTop = 180.25,
        };

        var json = JsonSerializer.Serialize(original);
        var restored = JsonSerializer.Deserialize<Settings>(json);

        Assert.NotNull(restored);
        Assert.False(restored.GlobalHotkeysEnabled);
        Assert.Equal("Ctrl+Alt+H", restored.HotkeyToggleVisible);
        Assert.Equal("Ctrl+Alt+C", restored.HotkeyToggleClickThrough);
        Assert.Equal("Ctrl+Alt+S", restored.HotkeyOpenSettings);
        Assert.True(restored.HoverPeekEnabled);
        Assert.Equal(0.25, restored.HoverPeekOpacity);
        Assert.Equal(240.5, restored.LastFreeLeft);
        Assert.Equal(180.25, restored.LastFreeTop);
    }
}
