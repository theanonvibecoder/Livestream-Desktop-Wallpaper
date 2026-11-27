using ActiveWallpaperAppForLivestreams;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class PlayerCommandTests
{
    [Fact]
    public void PlayerCommandIsCurrent_RejectsAnOlderSample()
    {
        Assert.True(WallpaperHost.PlayerCommandIsCurrent(3, 3));
        Assert.False(WallpaperHost.PlayerCommandIsCurrent(2, 3));
    }

    [Theory]
    [InlineData(true, true, "mute", "pauseVideo")]
    [InlineData(false, false, "unMute", "playVideo")]
    [InlineData(true, false, "mute", "playVideo")]
    [InlineData(false, true, "unMute", "pauseVideo")]
    public void BuildPlayerStateScript_SendsMuteAndTransportTogether(
        bool muted,
        bool paused,
        string muteFunc,
        string transportFunc)
    {
        var script = WallpaperHost.BuildPlayerStateScript(muted, paused);
        Assert.Contains($"func:'{muteFunc}'", script, StringComparison.Ordinal);
        Assert.Contains($"func:'{transportFunc}'", script, StringComparison.Ordinal);

        var otherTransport = transportFunc == "pauseVideo" ? "playVideo" : "pauseVideo";
        Assert.DoesNotContain($"func:'{otherTransport}'", script, StringComparison.Ordinal);
        Assert.Contains("__wallpaperReady = true", script, StringComparison.Ordinal);
        Assert.Contains(muted ? "__wallpaperMuted = true" : "__wallpaperMuted = false", script, StringComparison.Ordinal);
        Assert.Contains(paused ? "__wallpaperPaused = true" : "__wallpaperPaused = false", script, StringComparison.Ordinal);
        Assert.Contains("wallpaper-state", script, StringComparison.Ordinal);
        Assert.Contains(muted ? "el.volume = 0" : "el.volume = 1", script, StringComparison.Ordinal);
        Assert.Contains("setVolume", script, StringComparison.Ordinal);
        Assert.Contains("args:[100]", script, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildPlayerStateScript_UsesTheSavedVolumeWhenAudioIsOn()
    {
        var quiet = WallpaperHost.BuildPlayerStateScript(muted: false, paused: false, volume: 40);
        Assert.Contains("el.volume = 0.4", quiet, StringComparison.Ordinal);
        Assert.Contains("brightness(1)", quiet, StringComparison.Ordinal);
        var dim = WallpaperHost.BuildPlayerStateScript(muted: false, paused: false, volume: 40, brightness: 50);
        Assert.Contains("el.volume = 0.4", dim, StringComparison.Ordinal);
        Assert.Contains("brightness(0.5)", dim, StringComparison.Ordinal);
        Assert.Contains("brightness: 0.5", dim, StringComparison.Ordinal);
        Assert.DoesNotContain("el.volume = 0.5", dim, StringComparison.Ordinal);
        Assert.Contains("args:[40]", quiet, StringComparison.Ordinal);
        Assert.Contains("__wallpaperVolume = 0.4", quiet, StringComparison.Ordinal);

        var silenced = WallpaperHost.BuildPlayerStateScript(muted: true, paused: false, volume: 40);
        Assert.Contains("el.volume = 0", silenced, StringComparison.Ordinal);
        Assert.Contains("func:'mute'", silenced, StringComparison.Ordinal);
        Assert.Contains("args:[40]", silenced, StringComparison.Ordinal);
        Assert.Equal("0.4", WallpaperHost.FormatGain(40));
        Assert.Equal(0, WallpaperHost.ClampVolume(-5));
        Assert.Equal(100, WallpaperHost.ClampVolume(140));
    }

    [Fact]
    public void BuildPlayerKeepAliveScript_ReappliesMuteWithoutRestartingPlayback()
    {
        var script = WallpaperHost.BuildPlayerKeepAliveScript();
        Assert.Contains("window === window.top", script, StringComparison.Ordinal);
        Assert.Contains("https://wallpaper.invalid", script, StringComparison.Ordinal);
        Assert.Contains("wallpaper-state", script, StringComparison.Ordinal);
        Assert.Contains("__wallpaperVolume", script, StringComparison.Ordinal);
        Assert.Contains("setVolume", script, StringComparison.Ordinal);
        Assert.Contains("el.volume = 0", script, StringComparison.Ordinal);
        Assert.Contains("__wallpaperBrightness", script, StringComparison.Ordinal);
        Assert.Contains("el.style.filter", script, StringComparison.Ordinal);
        Assert.Contains("__wallpaperTimer", script, StringComparison.Ordinal);
        Assert.Contains("pauseVideo", script, StringComparison.Ordinal);
        Assert.Contains("unMute", script, StringComparison.Ordinal);
        Assert.DoesNotContain("playVideo", script, StringComparison.Ordinal);
    }
}
