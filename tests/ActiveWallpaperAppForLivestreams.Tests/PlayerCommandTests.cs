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
    }
}
