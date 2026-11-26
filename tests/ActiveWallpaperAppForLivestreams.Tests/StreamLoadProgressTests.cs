using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class StreamLoadProgressTests
{
    [Fact]
    public void Estimate_StartsAtTheStageFloorAndApproachesTheCap()
    {
        Assert.Equal(StreamLoadProgress.FindingStart, StreamLoadProgress.EstimatePercent(StreamLoadProgress.Phase.FindingBroadcast, TimeSpan.Zero));
        Assert.Equal(StreamLoadProgress.OpeningStart, StreamLoadProgress.EstimatePercent(StreamLoadProgress.Phase.OpeningPlayer, TimeSpan.Zero));
        Assert.Equal(StreamLoadProgress.PictureStart, StreamLoadProgress.EstimatePercent(StreamLoadProgress.Phase.WaitingForPicture, TimeSpan.Zero));

        var finding = StreamLoadProgress.EstimatePercent(StreamLoadProgress.Phase.FindingBroadcast, YouTubeUrlHelper.LiveLookupTimeout);
        Assert.InRange(finding, StreamLoadProgress.FindingStart + 1, StreamLoadProgress.FindingCap - 1);

        var late = StreamLoadProgress.EstimatePercent(StreamLoadProgress.Phase.FindingBroadcast, TimeSpan.FromMinutes(5));
        Assert.Equal(StreamLoadProgress.FindingCap, late);
        Assert.True(late > finding);
        Assert.True(late < 100);
    }

    [Fact]
    public void FormatMessage_NamesTheStreamAndTheStage()
    {
        Assert.Equal(
            "Loading \"Dustups Ranch (Sierra Blanca, TX, USA)\". About 42% — opening the player.",
            StreamLoadProgress.FormatMessage("  Dustups   Ranch (Sierra Blanca, TX, USA) \n", StreamLoadProgress.Phase.OpeningPlayer, 42));
        Assert.Equal(
            "Loading the livestream. About 8% — finding the livestream.",
            StreamLoadProgress.FormatMessage("   ", StreamLoadProgress.Phase.FindingBroadcast, 8));
        Assert.Equal(
            "Loading \"Nest cam\". About 92% — waiting for the picture.",
            StreamLoadProgress.FormatMessage("Nest cam", StreamLoadProgress.Phase.WaitingForPicture, 240));
    }

    [Theory]
    [InlineData(320, 2, 0, true)]
    [InlineData(320, 1, 0, false)]
    [InlineData(0, 4, 0, false)]
    [InlineData(0, 0, 0.3, true)]
    [InlineData(null, null, 0, false)]
    public void PictureIsReady_WaitsForADecodedFrameOrMovement(int? width, int? readyState, double current, bool expected)
    {
        Assert.Equal(expected, StreamLoadProgress.PictureIsReady(width, readyState, current));
    }

    [Fact]
    public void LoadingShell_CarriesTheEstimateAndClearsWhenThePictureIsUp()
    {
        var finding = YouTubeUrlHelper.PlayerShellLoadingUrl(
            "Loading \"Dustups Ranch (Sierra Blanca, TX, USA)\". About 8% — finding the livestream.",
            8,
            3);
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(finding));
        Assert.True(YouTubeUrlHelper.ShellShowsLoading(finding));
        Assert.False(YouTubeUrlHelper.ShellHasEmbed(finding));
        Assert.True(YouTubeUrlHelper.TryReadLoadingId(finding, out var id));
        Assert.Equal(3, id);

        var embed = YouTubeUrlHelper.PlayerShellNavigationUrl(
            "https://www.youtube.com/embed/dQw4w9WgXcQ?autoplay=1",
            unavailableMessage: null,
            "Loading \"Dustups Ranch (Sierra Blanca, TX, USA)\". About 42% — opening the player.",
            42,
            4);
        Assert.Contains("src=", embed, StringComparison.Ordinal);
        Assert.Contains("loading=1", embed, StringComparison.Ordinal);
        Assert.Contains("loadpct=42", embed, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.ShellHasEmbed(embed));
        Assert.False(YouTubeUrlHelper.ShellIsNotice(embed));
        Assert.True(YouTubeUrlHelper.ShellIsNotice(
            YouTubeUrlHelper.PlayerShellNoticeUrl("Livestream \"Dustups Ranch (Sierra Blanca, TX, USA)\" is unavailable.")));

        var script = WallpaperHost.BuildLoadingScript("Say \"hello\"", 42, 4);
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize("Say \"hello\""), script, StringComparison.Ordinal);
        Assert.Contains("id!=='4'", script, StringComparison.Ordinal);
        Assert.Contains("__wallpaperPictureReady===true", script, StringComparison.Ordinal);
        Assert.Contains("return 'ready'", script, StringComparison.Ordinal);
        Assert.True(WallpaperHost.LoadingScriptReportsReady("\"ready\""));
        Assert.False(WallpaperHost.LoadingScriptReportsReady("\"pending\""));
        Assert.False(WallpaperHost.LoadingScriptReportsReady("\"loading\""));

        Assert.Contains("wallpaperSetLoading", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("id = 'loading'", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("flex-direction:column", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("tabular-nums", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains(".pct{display:inline-block;width:5ch;text-align:right", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("placeLoadingText", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("text-wrap:balance", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("#loading .title,#loading .status{display:block", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains(".about,#loading .pct,#loading .phase{white-space:nowrap", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.DoesNotContain("#loading .status{white-space:nowrap", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("createElement('p')", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("about.textContent = 'About '", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains(".phase{display:inline-grid", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("finding the livestream.", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("waiting for the picture.", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("ready >= 2", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("current > 0.25", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.DoesNotContain("|| 'Livestream is unavailable.'", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);

        var keepAlive = WallpaperHost.BuildPlayerKeepAliveScript();
        Assert.Contains("ready: el.readyState", keepAlive, StringComparison.Ordinal);
        Assert.Contains("width: el.videoWidth", keepAlive, StringComparison.Ordinal);
    }
}
