using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class StreamSwitchTests
{
    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    public void Choose_HoldsAWorkingStreamUntilADifferentLivestreamIsConfirmed(
        bool working,
        bool same,
        bool needsConfirmation,
        bool confirmFirst)
    {
        var decision = StreamSwitch.Choose(working, same, needsConfirmation);
        Assert.Equal(
            confirmFirst ? StreamSwitch.Decision.ConfirmFirst : StreamSwitch.Decision.ReplaceNow,
            decision);
    }

    [Theory]
    [InlineData(false, "channel-live-embed", true)]
    [InlineData(false, "video-embed", true)]
    [InlineData(false, "channel-live-page", false)]
    [InlineData(true, "video-embed", false)]
    [InlineData(false, "unavailable-notice", false)]
    public void CatalogNeedsConfirmation_SkipsRecordings(bool recording, string? kind, bool expected)
    {
        Assert.Equal(expected, StreamSwitch.CatalogNeedsConfirmation(recording, kind));
    }

    [Theory]
    [InlineData("channel-live-embed", true)]
    [InlineData("video-embed", false)]
    [InlineData("channel-live-page", false)]
    public void PastedUrlNeedsConfirmation_OnlyForChannelLive(string? kind, bool expected)
    {
        Assert.Equal(expected, StreamSwitch.PastedUrlNeedsConfirmation(kind));
    }

    [Fact]
    public void Detail_KeepsTheCurrentStreamAndFitsTheCue()
    {
        Assert.Equal(
            "Wolf Cam. The current one stays on.",
            StreamSwitch.Detail("  Wolf   Cam \n"));
        Assert.Equal("That livestream. The current one stays on.", StreamSwitch.Detail("  "));
        var longName = StreamSwitch.Detail("Dustups Ranch (Sierra Blanca, TX, USA)");
        Assert.StartsWith("Dustups Ranch", longName, StringComparison.Ordinal);
        Assert.EndsWith("The current one stays on.", longName, StringComparison.Ordinal);
        Assert.Contains("…", longName, StringComparison.Ordinal);
        Assert.DoesNotContain("unavailable.", longName, StringComparison.Ordinal);

        Assert.Equal(TrayPointerWindow.StartupTitle, TrayPointerWindow.CueCopy(null, null).Title);
        Assert.Equal(AppVersion.ProductName, TrayPointerWindow.CueCopy(null, "  ").Detail);
        Assert.Equal(
            (StreamSwitch.UnavailableTitle, "Wolf Cam. The current one stays on."),
            TrayPointerWindow.CueCopy(StreamSwitch.UnavailableTitle, StreamSwitch.Detail("Wolf Cam")));
    }
}
