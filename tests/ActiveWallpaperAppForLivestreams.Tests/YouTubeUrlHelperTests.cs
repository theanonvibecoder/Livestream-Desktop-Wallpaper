using System.Net.Http;
using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;
using App = ActiveWallpaperAppForLivestreams.App;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class YouTubeUrlHelperTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    public void TryResolve_VideoUrls_ProduceOfficialEmbed(string input, string videoId)
    {
        Assert.True(YouTubeUrlHelper.TryResolve(input, muted: true, channelIdHint: null, out var target, out var error), error);
        Assert.True(target.IsOfficialEmbed);
        Assert.Equal("video-embed", target.Kind);
        Assert.Contains($"/embed/{videoId}?", target.Url, StringComparison.Ordinal);
        Assert.Contains("mute=1", target.Url, StringComparison.Ordinal);
        Assert.Contains("autoplay=1", target.Url, StringComparison.Ordinal);
        Assert.Contains("enablejsapi=1", target.Url, StringComparison.Ordinal);
        Assert.Contains("origin=https%3A%2F%2Fwallpaper.invalid", target.Url, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.ShouldUsePlayerShell(target.Url));
    }

    [Fact]
    public void TryResolve_ChannelLiveWithUcId_ProducesLiveStreamEmbed()
    {
        const string channelId = "UCuH95ifiMkXSCEj5TEdc_Cw";
        var input = "https://www.youtube.com/@dustupstexas/live";

        Assert.True(YouTubeUrlHelper.TryResolve(input, muted: false, channelId, out var target, out var error), error);
        Assert.True(target.IsOfficialEmbed);
        Assert.Equal("channel-live-embed", target.Kind);
        Assert.Contains($"channel={channelId}", target.Url, StringComparison.Ordinal);
        Assert.Contains("mute=0", target.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void TryResolve_LiveStreamEmbed_KeepsChannelQuery()
    {
        const string channelId = "UCuH95ifiMkXSCEj5TEdc_Cw";
        var input = $"https://www.youtube.com/embed/live_stream?channel={channelId}";

        Assert.True(YouTubeUrlHelper.TryResolve(input, muted: true, channelIdHint: null, out var target, out var error), error);
        Assert.Equal("channel-live-embed", target.Kind);
        Assert.Contains($"channel={channelId}", target.Url, StringComparison.Ordinal);
        Assert.Contains("/embed/live_stream?", target.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void TryResolve_LiveStreamEmbedWithoutChannel_Fails()
    {
        Assert.False(YouTubeUrlHelper.TryResolve(
            "https://www.youtube.com/embed/live_stream",
            muted: true,
            channelIdHint: null,
            out _,
            out var error));
        Assert.Contains("channel", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryExtractVideoId_RejectsReservedEmbedTokens()
    {
        Assert.False(YouTubeUrlHelper.TryExtractVideoId(
            new Uri("https://www.youtube.com/embed/live_stream?channel=UCuH95ifiMkXSCEj5TEdc_Cw"),
            out _));
        Assert.False(YouTubeUrlHelper.TryExtractVideoId(
            new Uri("https://www.youtube.com/embed/videoseries?list=PLabcdefghijklmnop"),
            out _));
    }

    [Theory]
    [InlineData(false, "autoplay=1")]
    [InlineData(true, "autoplay=0")]
    public void TryResolve_AutoplayFollowsPaused(bool paused, string expected)
    {
        Assert.True(YouTubeUrlHelper.TryResolve(
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            muted: true,
            channelIdHint: null,
            out var embed,
            out var embedError,
            paused: paused), embedError);
        Assert.Contains(expected, embed.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(paused ? "autoplay=1" : "autoplay=0", embed.Url, StringComparison.Ordinal);

        Assert.True(YouTubeUrlHelper.TryResolve(
            "https://www.youtube.com/@dustupstexas/live",
            muted: true,
            channelIdHint: null,
            out var live,
            out var liveError,
            paused: paused), liveError);
        Assert.Contains(expected, live.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(paused ? "autoplay=1" : "autoplay=0", live.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void TryResolve_HandleLiveWithoutChannelId_FallsBackToLivePage()
    {
        var input = "https://www.youtube.com/@dustupstexas/live";

        Assert.True(YouTubeUrlHelper.TryResolve(input, muted: true, channelIdHint: null, out var target, out var error), error);
        Assert.False(target.IsOfficialEmbed);
        Assert.Equal("channel-live-page", target.Kind);
        Assert.Contains("@dustupstexas/live", target.Url, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mute=1", target.Url, StringComparison.Ordinal);
        Assert.False(YouTubeUrlHelper.ShouldUsePlayerShell(target.Url));
        Assert.DoesNotContain("origin=", target.Url, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryResolve_Empty_Fails(string? input)
    {
        Assert.False(YouTubeUrlHelper.TryResolve(input, muted: true, null, out _, out var error));
        Assert.Contains("empty", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryResolve_BrokenPercentEscape_DoesNotThrow()
    {
        var broken = YouTubeUrlHelper.TryResolve(
            "https://www.youtube.com/watch?v=%ZZ",
            muted: true,
            channelIdHint: null,
            out _,
            out var error);
        Assert.False(broken);
        Assert.False(string.IsNullOrWhiteSpace(error));

        Assert.True(YouTubeUrlHelper.TryResolve(
            "https://www.youtube.com/watch?bad=%ZZ&v=dQw4w9WgXcQ",
            muted: true,
            channelIdHint: null,
            out var target,
            out var kept), kept);
        Assert.Contains("/embed/dQw4w9WgXcQ?", target.Url, StringComparison.Ordinal);
        Assert.NotEqual(
            "https://youtube.com/watch?v=dQw4w9WgXcQ",
            YouTubeUrlHelper.CanonicalStreamKey("https://www.youtube.com/watch?v=%ZZ"));
    }

    [Theory]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/temp/video.html")]
    public void TryResolve_NonYouTubeOrUnsafe_Fails(string input)
    {
        Assert.False(YouTubeUrlHelper.TryResolve(input, muted: true, null, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ?autoplay=1", true)]
    [InlineData("about:blank", true)]
    [InlineData("https://accounts.google.com/ServiceLogin", true)]
    [InlineData("https://evil.example/path", false)]
    [InlineData("file:///C:/secret.txt", false)]
    [InlineData("http://www.youtube.com/embed/dQw4w9WgXcQ", false)]
    [InlineData("https://user:secret@www.youtube.com/embed/dQw4w9WgXcQ", false)]
    [InlineData("https://rr3---sn.googlevideo.com/videoplayback?id=1", false)]
    [InlineData("https://youtube.com.evil.example/embed/dQw4w9WgXcQ", false)]
    public void IsAllowedWebViewNavigation_RespectsAllowlist(string uri, bool expected)
    {
        Assert.Equal(expected, YouTubeUrlHelper.IsAllowedWebViewNavigation(uri));
    }

    [Fact]
    public void IsAllowedWebViewNavigation_AllowsMediaHostsOnlyInAChildFrame()
    {
        const string media = "https://rr3---sn.googlevideo.com/videoplayback?id=1&token=secret";
        Assert.False(YouTubeUrlHelper.IsAllowedWebViewNavigation(media));
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(media, childFrame: true));
        Assert.False(YouTubeUrlHelper.IsAllowedWebViewNavigation(
            "https://wallpaper.invalid/player.html",
            childFrame: true));
        Assert.Equal("rr3---sn.googlevideo.com", YouTubeUrlHelper.HostForLog(media));
        Assert.DoesNotContain("secret", YouTubeUrlHelper.HostForLog(media), StringComparison.Ordinal);
        Assert.Equal(
            "www.youtube.com",
            YouTubeUrlHelper.HostForLog("https://www.youtube.com/@example/live?si=secret-token"));
        Assert.Equal("javascript", YouTubeUrlHelper.HostForLog("javascript:alert(1)"));
        Assert.True(YouTubeUrlHelper.IsTrustedYouTubeDocumentUri(
            new Uri("https://www.youtube.com/channel/UCuH95ifiMkXSCEj5TEdc_Cw/live")));
        Assert.False(YouTubeUrlHelper.IsTrustedYouTubeDocumentUri(new Uri("https://evil.example/live")));
        Assert.False(YouTubeUrlHelper.IsTrustedYouTubeDocumentUri(new Uri("http://www.youtube.com/live")));
    }

    [Fact]
    public void BrowserDocumentHeaders_MatchANormalEdgeNavigation()
    {
        var headers = YouTubeUrlHelper.BrowserDocumentHeaders()
            .ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

        Assert.Matches(
            @"Chrome/\d+\.0\.0\.0 Safari/537\.36 Edg/\d+\.0\.0\.0$",
            headers["User-Agent"]);
        var major = System.Text.RegularExpressions.Regex.Match(headers["User-Agent"], @"Chrome/(\d+)\.0\.0\.0");
        Assert.True(major.Success);
        Assert.Equal(
            YouTubeUrlHelper.EdgeClientHintBrands(int.Parse(major.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)),
            headers["sec-ch-ua"]);
        Assert.StartsWith("text/html", headers["Accept"], StringComparison.Ordinal);
        Assert.Contains("en-US", headers["Accept-Language"], StringComparison.Ordinal);
        Assert.Equal("document", headers["Sec-Fetch-Dest"]);
        Assert.Equal("navigate", headers["Sec-Fetch-Mode"]);
        Assert.Equal("none", headers["Sec-Fetch-Site"]);
        Assert.Equal("?1", headers["Sec-Fetch-User"]);
        Assert.Contains("Chromium", headers["sec-ch-ua"], StringComparison.Ordinal);
        Assert.Equal("?0", headers["sec-ch-ua-mobile"]);
        Assert.Equal("\"Windows\"", headers["sec-ch-ua-platform"]);

        using var client = new HttpClient();
        Assert.True(YouTubeUrlHelper.TryApplyBrowserDocumentHeaders(client.DefaultRequestHeaders));
        Assert.Contains("text/html", client.DefaultRequestHeaders.Accept.ToString(), StringComparison.Ordinal);
        Assert.Contains("Mozilla/5.0", client.DefaultRequestHeaders.UserAgent.ToString(), StringComparison.Ordinal);
        Assert.True(client.DefaultRequestHeaders.Contains("Sec-Fetch-Mode"));
        Assert.True(client.DefaultRequestHeaders.Contains("sec-ch-ua"));
    }

    [Fact]
    public void EdgeDocumentUserAgent_MatchesTheReducedRuntimeString()
    {
        Assert.Equal(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/157.0.0.0 Safari/537.36 Edg/157.0.0.0",
            YouTubeUrlHelper.EdgeDocumentUserAgent("157.0.4341.60"));
        Assert.DoesNotContain("4341", YouTubeUrlHelper.EdgeDocumentUserAgent("157.0.4341.60"), StringComparison.Ordinal);
        Assert.Equal(
            "\"Not-A.Brand\";v=\"99\", \"Microsoft Edge\";v=\"157\", \"Chromium\";v=\"157\"",
            YouTubeUrlHelper.EdgeClientHintBrands(157));
        Assert.Equal(
            "\"Not_A Brand\";v=\"8\", \"Chromium\";v=\"120\", \"Microsoft Edge\";v=\"120\"",
            YouTubeUrlHelper.EdgeClientHintBrands(120));
    }

    [Fact]
    public async Task LookupActiveLiveBroadcast_InvalidChannelIsOfflineNotAFailedRequest()
    {
        var lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync("not-a-channel");
        Assert.True(lookup.Completed);
        Assert.Null(lookup.VideoId);
        Assert.Null(await YouTubeUrlHelper.TryGetActiveLiveVideoIdAsync("not-a-channel"));
    }

    [Fact]
    public void LiveBroadcastRefresh_SwitchesOnlyToADifferentLiveVideo()
    {
        Assert.InRange(
            YouTubeUrlHelper.LiveBroadcastRefreshInterval,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3));

        var live = new YouTubeUrlHelper.LiveBroadcastLookup(true, "abcdefghijk");
        Assert.False(YouTubeUrlHelper.ShouldSwitchLiveBroadcast("abcdefghijk", live));
        Assert.False(YouTubeUrlHelper.ShouldSwitchLiveBroadcast("abcdefghijk", new YouTubeUrlHelper.LiveBroadcastLookup(false, null)));
        Assert.False(YouTubeUrlHelper.ShouldSwitchLiveBroadcast("abcdefghijk", new YouTubeUrlHelper.LiveBroadcastLookup(true, null)));
        Assert.True(YouTubeUrlHelper.ShouldSwitchLiveBroadcast(null, live));
        Assert.True(YouTubeUrlHelper.ShouldSwitchLiveBroadcast("aaaaaaaaaaa", live));
    }

    [Fact]
    public void ChooseFollowedBroadcast_KeepsTheVideoTheFollowJustFound()
    {
        const string channel = "UCuH95ifiMkXSCEj5TEdc_Cw";
        const string other = "UC8NnosPOvXnm0O1u5YnLQiw";
        var found = new YouTubeUrlHelper.LiveBroadcastLookup(true, "ngoZMdZ_jeA");
        var offline = new YouTubeUrlHelper.LiveBroadcastLookup(true, null);
        var failed = new YouTubeUrlHelper.LiveBroadcastLookup(false, null);

        Assert.Equal("ngoZMdZ_jeA", YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(found, "abcdefghijk", channel, channel, "zzzzzzzzzzz"));
        Assert.Null(YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(offline, null, channel, channel, "ngoZMdZ_jeA"));
        Assert.Equal("abcdefghijk", YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(failed, "abcdefghijk", channel, channel, "ngoZMdZ_jeA"));
        Assert.Equal("ngoZMdZ_jeA", YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(failed, null, channel, channel, "ngoZMdZ_jeA"));
        Assert.Null(YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(failed, null, channel, other, "ngoZMdZ_jeA"));
        Assert.Null(YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(failed, null, channel, channel, "live_stream"));
        Assert.Null(YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(failed, null, channel, channel, null));
    }

    [Fact]
    public void LiveLookup_IsPreparedBeforeTheNavigationLock()
    {
        const string channel = "UCuH95ifiMkXSCEj5TEdc_Cw";
        const string other = "UC8NnosPOvXnm0O1u5YnLQiw";
        Assert.True(App.QuitNavigationLockWait < YouTubeUrlHelper.LiveLookupTimeout);
        Assert.True(App.QuitNavigationLockWait >= TimeSpan.FromSeconds(1));
        Assert.True(App.QuitPlayerDrainWait > TimeSpan.Zero);
        Assert.True(App.QuitPlayerDrainWait <= App.QuitNavigationLockWait);
        Assert.True(App.QuitNavigationStopWait > TimeSpan.Zero);
        Assert.True(App.QuitNavigationStopWait <= TimeSpan.FromSeconds(5));
        Assert.True(App.QuitWebViewDisposeWait > TimeSpan.Zero);
        Assert.True(App.QuitWebViewDisposeWait <= App.QuitNavigationLockWait);

        Assert.Equal(
            channel,
            YouTubeUrlHelper.ChannelIdForLiveLookup(
                "https://www.youtube.com/@dustupstexas/live",
                channel,
                muted: true,
                paused: false));
        Assert.Equal(
            channel,
            YouTubeUrlHelper.ChannelIdForLiveLookup(
                "https://www.youtube.com/embed/live_stream?channel=" + channel,
                channelIdHint: null,
                muted: true,
                paused: false));
        Assert.Null(YouTubeUrlHelper.ChannelIdForLiveLookup(
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            channelIdHint: null,
            muted: true,
            paused: false));
        Assert.Null(YouTubeUrlHelper.ChannelIdForLiveLookup(
            "https://www.youtube.com/@dustupstexas/live",
            channelIdHint: null,
            muted: true,
            paused: false));

        Assert.True(YouTubeUrlHelper.CanUsePreparedLiveLookup(channel, channel, hasPrepared: true));
        Assert.False(YouTubeUrlHelper.CanUsePreparedLiveLookup(channel, other, hasPrepared: true));
        Assert.False(YouTubeUrlHelper.CanUsePreparedLiveLookup(channel, channel, hasPrepared: false));
        Assert.False(YouTubeUrlHelper.CanUsePreparedLiveLookup(null, channel, hasPrepared: true));

        const string dustups = "https://www.youtube.com/@dustupstexas/live";
        const string wolves = "https://www.youtube.com/watch?v=deRE0lmDDu4";
        Assert.False(YouTubeUrlHelper.IsStaleNavigationRequest(dustups, channel, dustups, channel));
        Assert.False(YouTubeUrlHelper.IsStaleNavigationRequest(dustups, null, dustups, string.Empty));
        Assert.True(YouTubeUrlHelper.IsStaleNavigationRequest(dustups, channel, wolves, channel));
        Assert.True(YouTubeUrlHelper.IsStaleNavigationRequest(dustups, channel, dustups, other));
    }

    [Fact]
    public void ReadPlaybackOrientation_UsesPlayerMicroformatPixels()
    {
        Assert.Equal(
            YouTubeUrlHelper.PlaybackOrientation.Landscape,
            YouTubeUrlHelper.ReadPlaybackOrientation(
                "ytInitialPlayerResponse{\"widthPixels\":1920,\"heightPixels\":1080}"));
        Assert.Equal(
            YouTubeUrlHelper.PlaybackOrientation.Portrait,
            YouTubeUrlHelper.ReadPlaybackOrientation(
                "ytInitialPlayerResponse{\"widthPixels\":1080,\"heightPixels\":1920}"));
        Assert.Equal(
            YouTubeUrlHelper.PlaybackOrientation.Landscape,
            YouTubeUrlHelper.ReadPlaybackOrientation(
                "ytInitialPlayerResponse{\"widthPixels\":1080,\"heightPixels\":1080}"));
        Assert.Equal(
            YouTubeUrlHelper.PlaybackOrientation.Unknown,
            YouTubeUrlHelper.ReadPlaybackOrientation("ytInitialPlayerResponse without sizes"));
        Assert.Equal(
            YouTubeUrlHelper.PlaybackOrientation.Unknown,
            YouTubeUrlHelper.ReadPlaybackOrientation(null));
    }

    [Fact]
    public void ChooseLandscapeDustupsLive_PrefersLandscapeWhenCurrentIsPortrait()
    {
        const string portrait = "portrait000";
        const string landscape = "landscape00";
        var alternatives = new (string VideoId, YouTubeUrlHelper.PlaybackOrientation Orientation)[]
        {
            (portrait, YouTubeUrlHelper.PlaybackOrientation.Portrait),
            ("upcoming000", YouTubeUrlHelper.PlaybackOrientation.Unknown),
            (landscape, YouTubeUrlHelper.PlaybackOrientation.Landscape)
        };

        Assert.Equal(
            landscape,
            YouTubeUrlHelper.ChooseLandscapeDustupsLive(
                portrait,
                YouTubeUrlHelper.PlaybackOrientation.Portrait,
                alternatives));
        Assert.Equal(
            portrait,
            YouTubeUrlHelper.ChooseLandscapeDustupsLive(
                portrait,
                YouTubeUrlHelper.PlaybackOrientation.Landscape,
                alternatives));
        Assert.Equal(
            portrait,
            YouTubeUrlHelper.ChooseLandscapeDustupsLive(
                portrait,
                YouTubeUrlHelper.PlaybackOrientation.Portrait,
                Array.Empty<(string, YouTubeUrlHelper.PlaybackOrientation)>()));
        Assert.True(YouTubeUrlHelper.IsDustupsRanchChannel(RecordedBroadcasts.DustupsRanchChannelId));
        Assert.False(YouTubeUrlHelper.IsDustupsRanchChannel("UC8NnosPOvXnm0O1u5YnLQiw"));
    }

    [Fact]
    public void ReadActiveLiveVideoId_RequiresTheCanonicalVideoToBeOnAir()
    {
        const string id = "ngoZMdZ_jeA";
        var live = WatchPage(id, "\"lengthSeconds\":\"0\",\"isLive\":true,\"isLiveContent\":true");
        Assert.Equal(id, YouTubeUrlHelper.ReadActiveLiveVideoId(live));
        Assert.Equal(id, YouTubeUrlHelper.ClassifyLiveDocument(live).VideoId);
        Assert.True(YouTubeUrlHelper.ClassifyListedPlayback(live, id));

        // A finished livestream keeps isLiveContent and can still answer oEmbed.
        var recording = WatchPage(id, "\"lengthSeconds\":\"4554\",\"isLiveContent\":true");
        Assert.Null(YouTubeUrlHelper.ReadActiveLiveVideoId(recording));
        var recordingLookup = YouTubeUrlHelper.ClassifyLiveDocument(recording);
        Assert.True(recordingLookup.Completed);
        Assert.Null(recordingLookup.VideoId);
        Assert.False(YouTubeUrlHelper.ClassifyListedPlayback(recording, id));

        var otherLive = recording + "{\"videoDetails\":{\"videoId\":\"abcdefghijk\",\"lengthSeconds\":\"0\",\"isLive\":true}}";
        Assert.Null(YouTubeUrlHelper.ReadActiveLiveVideoId(otherLive));

        var described =
            "<html>ytInitialPlayerResponse<link rel=\"canonical\" href=\"https://www.youtube.com/watch?v="
            + id
            + "\">{\"videoDetails\":{\"videoId\":\""
            + id
            + "\",\"shortDescription\":\"quote "
            + "\"isLive\":true"
            + " later\"}}";
        Assert.Contains("\"isLive\":true", described, StringComparison.Ordinal);
        Assert.Null(YouTubeUrlHelper.ReadActiveLiveVideoId(described));

        var liveNow = WatchPage(id, "\"isLiveNow\":true");
        Assert.Equal(id, YouTubeUrlHelper.ReadActiveLiveVideoId(liveNow));

        var shell = "<html>ytInitialData<link rel=\"canonical\" href=\"https://www.youtube.com/channel/UCuH95ifiMkXSCEj5TEdc_Cw\">";
        Assert.Null(YouTubeUrlHelper.ReadActiveLiveVideoId(shell));
        var shellLookup = YouTubeUrlHelper.ClassifyLiveDocument(shell);
        Assert.False(shellLookup.Completed);
        Assert.Null(shellLookup.VideoId);

        Assert.Null(YouTubeUrlHelper.ReadActiveLiveVideoId(null));
        Assert.False(YouTubeUrlHelper.ClassifyLiveDocument("enable javascript").Completed);
        Assert.Null(YouTubeUrlHelper.ClassifyListedPlayback(live.Replace("ytInitialPlayerResponse", "removed"), id));
        Assert.False(YouTubeUrlHelper.ClassifyListedPlayback(live, "abcdefghijk"));
    }

    private static string WatchPage(string id, string detailsFields) =>
        "<html>ytInitialPlayerResponse"
        + $"<link rel=\"canonical\" href=\"https://www.youtube.com/watch?v={id}\">"
        + $"{{\"videoDetails\":{{\"videoId\":\"{id}\",{detailsFields}}}}}";

    [Fact]
    public void PlayerShell_HostsOnlyTheEmbedPage()
    {
        const string embed = "https://www.youtube.com/embed/dQw4w9WgXcQ?autoplay=1&mute=1";
        var shell = YouTubeUrlHelper.PlayerShellNavigationUrl(embed);
        Assert.StartsWith("https://wallpaper.invalid/player.html?src=", shell, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(shell));
        Assert.False(YouTubeUrlHelper.IsAllowedWebViewNavigation("https://wallpaper.invalid/secret.html"));
        Assert.False(YouTubeUrlHelper.IsAllowedWebViewNavigation("http://wallpaper.invalid/player.html"));
        Assert.Equal("https://wallpaper.invalid", YouTubeUrlHelper.EmbedFrameAncestor(embed));
        Assert.Null(YouTubeUrlHelper.EmbedFrameAncestor("https://www.youtube.com/@dustupstexas/live"));
    }

    [Fact]
    public void UnavailableStreamMessage_NamesTheSelectedStream()
    {
        const string named = "Livestream \"Dustups Ranch (Sierra Blanca, TX, USA)\" is unavailable.";
        Assert.Equal(named, YouTubeUrlHelper.UnavailableStreamMessage("Dustups Ranch (Sierra Blanca, TX, USA)"));
        Assert.Equal(
            "Livestream \"U.S. Fish & Wildlife Service\" is unavailable.",
            YouTubeUrlHelper.UnavailableStreamMessage("  U.S. Fish & Wildlife Service \n"));
        Assert.Equal(
            "Livestream is unavailable.",
            YouTubeUrlHelper.UnavailableStreamMessage("   "));

        var notice = YouTubeUrlHelper.PlayerShellNoticeUrl(named);
        Assert.StartsWith("https://wallpaper.invalid/player.html?notice=", notice, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("Dustups Ranch (Sierra Blanca, TX, USA)"), notice, StringComparison.Ordinal);
        Assert.DoesNotContain("<", notice, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(notice));

        var shell = YouTubeUrlHelper.PlayerShellNavigationUrl(
            "https://www.youtube.com/embed/dQw4w9WgXcQ?autoplay=1",
            named);
        Assert.Contains("&unavailable=", shell, StringComparison.Ordinal);
        Assert.Contains("textContent", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("get('notice')", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("get('unavailable')", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("wallpaperSetUnavailable", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("else hideFrame();", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        var noSrcAt = WallpaperHost.PlayerShellDocument.IndexOf("if (!src) {", StringComparison.Ordinal);
        var urlAt = WallpaperHost.PlayerShellDocument.IndexOf("var url;", noSrcAt, StringComparison.Ordinal);
        Assert.True(noSrcAt >= 0 && urlAt > noSrcAt);
        var noSrc = WallpaperHost.PlayerShellDocument[noSrcAt..urlAt];
        Assert.Contains("params.get('loading') === '1'", noSrc, StringComparison.Ordinal);
        Assert.Contains("hideFrame();", noSrc, StringComparison.Ordinal);
        Assert.DoesNotContain("if (!src) { hideFrame(); return; }", noSrc, StringComparison.Ordinal);
        Assert.Contains("catch (e) { hideFrame(); return; }", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        var hideFrameAt = WallpaperHost.PlayerShellDocument.IndexOf("function hideFrame()", StringComparison.Ordinal);
        var hideLoadingAt = WallpaperHost.PlayerShellDocument.IndexOf("function hideLoading()", StringComparison.Ordinal);
        Assert.True(hideFrameAt >= 0 && hideLoadingAt > hideFrameAt);
        var hideFrame = WallpaperHost.PlayerShellDocument[hideFrameAt..hideLoadingAt];
        Assert.Contains("removeAttribute('src')", hideFrame, StringComparison.Ordinal);
        Assert.Contains("hideLoading();", hideFrame, StringComparison.Ordinal);
        Assert.DoesNotContain("|| 'Livestream is unavailable.'", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Equal(
            "window.wallpaperSetUnavailable && window.wallpaperSetUnavailable(\"\");",
            WallpaperHost.BuildUnavailableMessageScript(null));
        Assert.Equal(
            "window.wallpaperSetUnavailable && window.wallpaperSetUnavailable("
            + System.Text.Json.JsonSerializer.Serialize("Livestream \"A & B\" is unavailable.")
            + ");",
            WallpaperHost.BuildUnavailableMessageScript("Livestream \"A & B\" is unavailable."));

        var shown = YouTubeUrlHelper.DesktopUnavailablePage(showNotice: true, "Dustups Ranch (Sierra Blanca, TX, USA)");
        Assert.Equal(notice, shown);
        var hidden = YouTubeUrlHelper.DesktopUnavailablePage(showNotice: false, "Dustups Ranch (Sierra Blanca, TX, USA)");
        Assert.Equal(YouTubeUrlHelper.PlayerShellBlankUrl, hidden);
        Assert.Equal("https://wallpaper.invalid/player.html", hidden);
        Assert.DoesNotContain("notice=", hidden, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(hidden));
    }

    [Fact]
    public void UnavailableStatusLine_FollowsTheCheckAndAutoSwitch()
    {
        Assert.Null(YouTubeUrlHelper.UnavailableStatusLine(false, otherLiveKnown: false, willSwitch: false, null));
        Assert.Equal(
            YouTubeUrlHelper.UnavailableCheckingLine,
            YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: false, willSwitch: false, null));
        Assert.Equal(
            YouTubeUrlHelper.UnavailableAutoSwitchLine,
            YouTubeUrlHelper.UnavailableStatusLine(false, otherLiveKnown: false, willSwitch: true, null));
        Assert.Equal(
            YouTubeUrlHelper.UnavailableCheckingAutoSwitchLine,
            YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: false, willSwitch: true, null));
        Assert.Null(YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: true, willSwitch: false, "Wolf"));
        Assert.Null(YouTubeUrlHelper.UnavailableStatusLine(false, otherLiveKnown: true, willSwitch: false, "Wolf"));
        Assert.Equal(
            "Switching to \"Wolf\".",
            YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: true, willSwitch: true, "Wolf"));
        Assert.Equal(
            "Switching to \"Wolf\".",
            YouTubeUrlHelper.UnavailableStatusLine(false, otherLiveKnown: true, willSwitch: true, "  Wolf \n"));
        Assert.Equal(
            YouTubeUrlHelper.UnavailableSwitchingKnownLine,
            YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: true, willSwitch: true, "  "));
        var knownLive = YouTubeUrlHelper.UnavailableStatusLine(true, otherLiveKnown: true, willSwitch: true, "Wolf");
        Assert.NotNull(knownLive);
        Assert.DoesNotContain("Checking", knownLive, StringComparison.Ordinal);
        Assert.DoesNotContain("first one found", knownLive, StringComparison.Ordinal);

        var detail = YouTubeUrlHelper.UnavailableCheckingAutoSwitchLine;
        var notice = YouTubeUrlHelper.PlayerShellNoticeUrl(
            YouTubeUrlHelper.UnavailableStreamMessage("Dustups Ranch (Sierra Blanca, TX, USA)"),
            detail);
        Assert.Contains("&detail=", notice, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("Checking other livestreams"), notice, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("The first one found will play."), notice, StringComparison.Ordinal);
        Assert.DoesNotContain("<", notice, StringComparison.Ordinal);
        Assert.True(YouTubeUrlHelper.IsAllowedWebViewNavigation(notice));
        Assert.Equal(
            notice,
            YouTubeUrlHelper.DesktopUnavailablePage(showNotice: true, "Dustups Ranch (Sierra Blanca, TX, USA)", detail));
        Assert.Equal(
            YouTubeUrlHelper.PlayerShellBlankUrl,
            YouTubeUrlHelper.DesktopUnavailablePage(showNotice: false, "Dustups Ranch (Sierra Blanca, TX, USA)", detail));

        var shell = YouTubeUrlHelper.PlayerShellNavigationUrl(
            "https://www.youtube.com/embed/dQw4w9WgXcQ?autoplay=1",
            YouTubeUrlHelper.UnavailableStreamMessage("Dustups Ranch (Sierra Blanca, TX, USA)"),
            unavailableDetail: YouTubeUrlHelper.UnavailableAutoSwitchLine);
        Assert.Contains("&unavailable=", shell, StringComparison.Ordinal);
        Assert.Contains("&detail=", shell, StringComparison.Ordinal);
        Assert.Contains(
            Uri.EscapeDataString(YouTubeUrlHelper.UnavailableAutoSwitchLine),
            shell,
            StringComparison.Ordinal);

        Assert.Contains("#notice .detail{display:none", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("font-size:0.72em", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("get('detail')", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("wallpaperSetNoticeDetail", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("showNotice(notice, unavailableDetail)", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("showNotice(unavailable, unavailableDetail)", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Equal(
            "window.wallpaperSetNoticeDetail && window.wallpaperSetNoticeDetail("
            + System.Text.Json.JsonSerializer.Serialize(YouTubeUrlHelper.UnavailableCheckingLine)
            + ");",
            WallpaperHost.BuildUnavailableDetailScript(YouTubeUrlHelper.UnavailableCheckingLine));
        Assert.Equal(
            "window.wallpaperSetNoticeDetail && window.wallpaperSetNoticeDetail(\"\");",
            WallpaperHost.BuildUnavailableDetailScript(null));
    }

    [Theory]
    [InlineData("https://www.youtube.com/@dustupstexas/live")]
    [InlineData("https://m.youtube.com/@DustUpsTexas/live?si=abc123")]
    [InlineData("https://youtube.com/@dustupstexas")]
    [InlineData("https://www.youtube.com/@dustupstexas/live/")]
    public void CanonicalStreamKey_TreatsChannelLiveAliasesAsOneStream(string input)
    {
        Assert.Equal(
            "https://youtube.com/@dustupstexas/live",
            YouTubeUrlHelper.CanonicalStreamKey(input));
    }

    [Fact]
    public void CanonicalStreamKey_VideoIdIgnoresHostAndTrackingButKeepsCase()
    {
        const string id = "deRE0lmDDu4";
        Assert.Equal(
            "https://youtube.com/watch?v=" + id,
            YouTubeUrlHelper.CanonicalStreamKey("https://youtu.be/" + id + "?feature=share"));
        Assert.Equal(
            "https://youtube.com/watch?v=" + id,
            YouTubeUrlHelper.CanonicalStreamKey("https://m.youtube.com/watch?v=" + id + "&si=zzz"));
        Assert.NotEqual(
            YouTubeUrlHelper.CanonicalStreamKey("https://youtu.be/" + id),
            YouTubeUrlHelper.CanonicalStreamKey("https://youtu.be/" + id.ToLowerInvariant()));
    }

    [Fact]
    public void NavigationLogs_RecordTheHostAndLeaveTheQueryOut()
    {
        var repo = FindRepoRoot();
        var host = File.ReadAllText(Path.Combine(
            repo, "src", "ActiveWallpaperAppForLivestreams", "WallpaperHost.xaml.cs"));
        var app = File.ReadAllText(Path.Combine(
            repo, "src", "ActiveWallpaperAppForLivestreams", "App.xaml.cs"));
        Assert.Contains(
            "Navigating WebView2 to {YouTubeUrlHelper.HostForLog(destination)}",
            host,
            StringComparison.Ordinal);
        Assert.Contains(
            "Resolved target failed WebView allowlist: {YouTubeUrlHelper.HostForLog(target.Url)}",
            app,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Navigating WebView2 to {destination}", host, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "Resolved target failed WebView allowlist: {target.Url}",
            app,
            StringComparison.Ordinal);
        Assert.DoesNotContain("GetAwaiter().GetResult()", app, StringComparison.Ordinal);
        Assert.Contains("stopping navigation and waiting for it to release", app, StringComparison.Ordinal);
        Assert.Contains("WebView dispose timed out", app, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "ActiveWallpaperAppForLivestreams", "App.xaml.cs")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repo root not found from " + AppContext.BaseDirectory);
    }
}
