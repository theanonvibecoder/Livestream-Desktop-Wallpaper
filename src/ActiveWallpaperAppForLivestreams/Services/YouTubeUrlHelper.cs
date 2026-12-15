using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using ActiveWallpaperAppForLivestreams.Models;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams.Services;

public static partial class YouTubeUrlHelper
{
    private static readonly Regex VideoIdRegex = VideoIdPattern();
    private static readonly Regex ChannelIdRegex = ChannelIdPattern();
    private static readonly HttpClient LiveLookup = CreateLiveLookup();

    public readonly record struct EmbedTarget(string Url, bool IsOfficialEmbed, string Kind);

    public static bool TryCreateEmbedUrl(
        string? input,
        bool muted,
        out string embedUrl,
        out string error,
        string? channelIdHint = null)
    {
        if (TryResolve(input, muted, channelIdHint, out var target, out error))
        {
            embedUrl = target.Url;
            return true;
        }

        embedUrl = string.Empty;
        return false;
    }

    public static bool TryCreateEmbedUrl(
        CatalogStream stream,
        bool muted,
        out string embedUrl,
        out string error) =>
        TryCreateEmbedUrl(stream.Url, muted, out embedUrl, out error, stream.ChannelId);

    public static bool TryResolve(
        string? input,
        bool muted,
        string? channelIdHint,
        out EmbedTarget target,
        out string error,
        bool paused = false)
    {
        target = default;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "URL is empty.";
            return false;
        }

        if (!TryNormalizeYouTubeUri(input, out var uri, out error))
        {
            return false;
        }

        var mute = muted ? "1" : "0";
        // A saved pause must not autoplay. The in-page pause script is best-effort and often loses to autoplay=1.
        var autoplay = paused ? "0" : "1";
        // origin must be the virtual-host page that iframes this embed. enablejsapi rejects a mismatch,
        // and a top-level embed has no parent origin, which is why the shell exists.
        var origin = Uri.EscapeDataString(PlayerShellOrigin);
        var common =
            $"autoplay={autoplay}&mute={mute}&controls=0&rel=0&modestbranding=1&playsinline=1&enablejsapi=1&origin={origin}";

        if (TryExtractVideoId(uri, out var videoId))
        {
            target = new EmbedTarget(
                $"https://www.youtube.com/embed/{videoId}?{common}",
                IsOfficialEmbed: true,
                Kind: "video-embed");
            return true;
        }

        var channelId = FirstValidChannelId(
            channelIdHint,
            ExtractChannelId(uri),
            GetQueryValue(uri.Query, "channel"));

        // "live_stream" is 11 characters, so it matches the video-id pattern, but it is a reserved embed path.
        // Treating it as a video drops ?channel= and plays the wrong target.
        if (IsLiveStreamEmbedPath(uri))
        {
            if (channelId is null)
            {
                error = "Channel live embed needs a channel id.";
                return false;
            }

            target = new EmbedTarget(
                $"https://www.youtube.com/embed/live_stream?channel={channelId}&{common}",
                IsOfficialEmbed: true,
                Kind: "channel-live-embed");
            return true;
        }

        var channelLive = LooksLikeChannelLiveOrChannelHome(uri);

        if (channelId is not null && (channelLive || !string.IsNullOrWhiteSpace(channelIdHint)))
        {
            target = new EmbedTarget(
                $"https://www.youtube.com/embed/live_stream?channel={channelId}&{common}",
                IsOfficialEmbed: true,
                Kind: "channel-live-embed");
            return true;
        }

        if (channelLive)
        {
            target = new EmbedTarget(
                BuildLivePageUrl(uri, muted, paused),
                IsOfficialEmbed: false,
                Kind: "channel-live-page");
            return true;
        }

        error = "Could not find a YouTube video id or channel live target in that URL.";
        return false;
    }

    /// <summary>
    /// Identity used to match a pasted or saved URL to a catalog stream.
    /// Host aliases, tracking query params, and a bare channel home do not change the stream.
    /// Video ids keep their case.
    /// </summary>
    internal static string? CanonicalStreamKey(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        if (!TryNormalizeYouTubeUri(input, out var uri, out _))
        {
            return null;
        }

        if (TryExtractVideoId(uri, out var videoId))
        {
            return "https://youtube.com/watch?v=" + videoId;
        }

        var host = CanonicalYouTubeHost(uri.Host);
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(CanonicalPathSegment)
            .ToArray();
        var path = ChannelPathForMatch(segments);
        var query = CanonicalIdentityQuery(uri.Query);
        return $"https://{host}{path}{query}";
    }

    /// <summary>
    /// Virtual host whose page iframes YouTube. .invalid is reserved and never a real site.
    /// </summary>
    internal const string PlayerShellHost = "wallpaper.invalid";

    internal const string PlayerShellOrigin = "https://wallpaper.invalid";

    /// <summary>Official embeds must load inside the shell. A full YouTube page stays top-level.</summary>
    internal static bool ShouldUsePlayerShell(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps || !IsYouTubeHost(uri.Host))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 1
               && string.Equals(segments[0], "embed", StringComparison.OrdinalIgnoreCase);
    }

    internal static string PlayerShellNavigationUrl(
        string embedUrl,
        string? unavailableMessage = null,
        string? loadingMessage = null,
        int loadingPercent = 0,
        int loadId = 0,
        string? unavailableDetail = null)
    {
        var url = $"{PlayerShellOrigin}/player.html?src={Uri.EscapeDataString(embedUrl)}";
        if (!string.IsNullOrWhiteSpace(unavailableMessage))
        {
            url += "&unavailable=" + Uri.EscapeDataString(unavailableMessage.Trim());
            url = AppendUnavailableDetail(url, unavailableDetail);
        }

        if (!string.IsNullOrEmpty(loadingMessage) && loadId > 0)
        {
            var percent = Math.Clamp(loadingPercent, 0, StreamLoadProgress.PictureCap);
            url += "&loading=1&loadid=" + loadId.ToString(CultureInfo.InvariantCulture)
                + "&loadpct=" + percent.ToString(CultureInfo.InvariantCulture)
                + "&loadtext=" + Uri.EscapeDataString(loadingMessage);
        }

        return url;
    }

    /// <summary>Black shell that shows the loading message before the embed URL is known.</summary>
    internal static string PlayerShellLoadingUrl(string message, int percent, int loadId)
    {
        var bounded = Math.Clamp(percent, 0, StreamLoadProgress.PictureCap);
        var id = loadId > 0 ? loadId : 1;
        return $"{PlayerShellOrigin}/player.html?loading=1&loadid={id.ToString(CultureInfo.InvariantCulture)}&loadpct={bounded.ToString(CultureInfo.InvariantCulture)}&loadtext={Uri.EscapeDataString(message ?? string.Empty)}";
    }

    internal static bool ShellShowsLoading(string? url) =>
        string.Equals(ReadShellQuery(url, "loading"), "1", StringComparison.Ordinal);

    internal static bool ShellHasEmbed(string? url) =>
        !string.IsNullOrEmpty(ReadShellQuery(url, "src"));

    internal static bool ShellIsNotice(string? url) =>
        !string.IsNullOrEmpty(ReadShellQuery(url, "notice"));

    internal static bool TryReadLoadingId(string? url, out int loadId)
    {
        loadId = 0;
        var text = ReadShellQuery(url, "loadid");
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out loadId) && loadId > 0;
    }

    private static string? ReadShellQuery(string? url, string key)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsPlayerShellNavigation(uri))
        {
            return null;
        }

        return GetQueryValue(uri.Query, key);
    }

    /// <summary>
    /// Shown instead of YouTube's "This video is unavailable" page, which does not name the stream.
    /// </summary>
    internal static string UnavailableStreamMessage(string? streamName)
    {
        var name = string.IsNullOrWhiteSpace(streamName)
            ? null
            : string.Join(' ', streamName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name is null
            ? "Livestream is unavailable."
            : $"Livestream \"{name}\" is unavailable.";
    }

    internal const string UnavailableCheckingLine = "Checking other livestreams.";

    internal const string UnavailableAutoSwitchLine = "The first livestream found will play.";

    internal const string UnavailableCheckingAutoSwitchLine =
        "Checking other livestreams. The first one found will play.";

    internal const string UnavailableSwitchingKnownLine = "Switching to a livestream that is already live.";

    /// <summary>
    /// Names the livestream auto-switch will play when one is already marked live.
    /// </summary>
    internal static string UnavailableSwitchingLine(string? liveName)
    {
        var name = string.IsNullOrWhiteSpace(liveName)
            ? null
            : string.Join(' ', liveName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name is null
            ? UnavailableSwitchingKnownLine
            : $"Switching to \"{name}\".";
    }

    /// <summary>
    /// The smaller line under the unavailable sentence.
    /// A known live stream is never described as a search. "Checking" is only for a catalog check
    /// that has not found another live stream yet. The first-found promise is only when auto-switch
    /// is waiting on that check. Null when there is nothing to add.
    /// </summary>
    internal static string? UnavailableStatusLine(
        bool checkInProgress,
        bool otherLiveKnown,
        bool willSwitch,
        string? knownLiveName)
    {
        if (otherLiveKnown)
        {
            return willSwitch ? UnavailableSwitchingLine(knownLiveName) : null;
        }

        if (!willSwitch)
        {
            return checkInProgress ? UnavailableCheckingLine : null;
        }

        return checkInProgress ? UnavailableCheckingAutoSwitchLine : UnavailableAutoSwitchLine;
    }

    internal static string PlayerShellNoticeUrl(string message, string? detail = null) =>
        AppendUnavailableDetail(
            $"{PlayerShellOrigin}/player.html?notice={Uri.EscapeDataString(message)}",
            detail);

    private static string AppendUnavailableDetail(string url, string? detail) =>
        string.IsNullOrWhiteSpace(detail)
            ? url
            : url + "&detail=" + Uri.EscapeDataString(detail.Trim());

    /// <summary>Black shell with no sentence. player.html draws nothing when notice and src are absent.</summary>
    internal static string PlayerShellBlankUrl => PlayerShellOrigin + "/player.html";

    /// <summary>
    /// Page shown when a finished lookup has nothing on air. The sentence stays off when the tray toggle is off.
    /// </summary>
    internal static string DesktopUnavailablePage(bool showNotice, string? streamName, string? detail = null) =>
        showNotice
            ? PlayerShellNoticeUrl(UnavailableStreamMessage(streamName), detail)
            : PlayerShellBlankUrl;

    /// <summary>
    /// Lets the shell frame an embed when YouTube's frame-ancestors header would otherwise refuse it.
    /// </summary>
    internal static string? EmbedFrameAncestor(string? uriString)
    {
        return ShouldUsePlayerShell(uriString) ? PlayerShellOrigin : null;
    }

    /// <summary>How often a channel wallpaper checks whether a new broadcast has replaced the one on screen.</summary>
    internal static readonly TimeSpan LiveBroadcastRefreshInterval = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The document fetch is longer than the quit wait for the navigation lock, so it has to finish
    /// before that lock is taken.
    /// </summary>
    internal static readonly TimeSpan LiveLookupTimeout = TimeSpan.FromSeconds(8);

    /// <summary>A completed lookup with a null video id means the channel is not live. Completed false means the request failed.</summary>
    internal readonly record struct LiveBroadcastLookup(bool Completed, string? VideoId);

    /// <summary>Desktop wallpaper prefers landscape Dustups lives over portrait phone cams.</summary>
    internal enum PlaybackOrientation
    {
        Unknown,
        Landscape,
        Portrait
    }

    /// <summary>
    /// /embed/live_stream?channel= stays on "This video is unavailable" even while the channel is live.
    /// The channel /live page names the broadcast that actually plays.
    /// </summary>
    internal static async Task<string?> TryGetActiveLiveVideoIdAsync(
        string? channelId,
        CancellationToken cancellationToken = default)
    {
        var lookup = await LookupActiveLiveBroadcastAsync(channelId, cancellationToken);
        return lookup.Completed ? lookup.VideoId : null;
    }

    internal static async Task<LiveBroadcastLookup> LookupActiveLiveBroadcastAsync(
        string? channelId,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidChannelId(channelId))
        {
            return new LiveBroadcastLookup(true, null);
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LiveLookupTimeout);
            using var response = await LiveLookup.GetAsync(
                "https://www.youtube.com/channel/" + channelId + "/live",
                timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || !IsTrustedYouTubeResponse(response))
            {
                return new LiveBroadcastLookup(false, null);
            }

            var html = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            var lookup = ClassifyLiveDocument(html);
            if (!IsDustupsRanchChannel(channelId)
                || !lookup.Completed
                || string.IsNullOrEmpty(lookup.VideoId)
                || ReadPlaybackOrientation(html) != PlaybackOrientation.Portrait)
            {
                return lookup;
            }

            // A fresh budget: the /live fetch already used the first timeout window.
            var landscape = await TryFindLandscapeDustupsLiveAsync(
                channelId!,
                lookup.VideoId,
                cancellationToken).ConfigureAwait(false);
            return landscape is null ? lookup : new LiveBroadcastLookup(true, landscape);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
        {
            return new LiveBroadcastLookup(false, null);
        }
    }

    /// <summary>
    /// When a Dustups Ranch live is portrait, prefer another Dustups live that is landscape.
    /// Returns the same id when the current video is not a portrait live, or when no landscape live is found.
    /// </summary>
    internal static async Task<string?> TryPreferLandscapeDustupsLiveAsync(
        string? channelId,
        string? videoId,
        CancellationToken cancellationToken = default)
    {
        if (!IsDustupsRanchChannel(channelId) || !IsPlayableVideoId(videoId))
        {
            return videoId;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LiveLookupTimeout);
            var html = await TryFetchDocumentAsync(
                "https://www.youtube.com/watch?v=" + videoId,
                timeout.Token).ConfigureAwait(false);
            if (html is null
                || !string.Equals(ReadActiveLiveVideoId(html), videoId, StringComparison.Ordinal)
                || ReadPlaybackOrientation(html) != PlaybackOrientation.Portrait)
            {
                return videoId;
            }

            return await TryFindLandscapeDustupsLiveAsync(channelId!, videoId, timeout.Token).ConfigureAwait(false)
                ?? videoId;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
        {
            return videoId;
        }
    }

    /// <summary>
    /// Pick a landscape Dustups live when the current live is portrait. Keeps the current id otherwise.
    /// </summary>
    internal static string? ChooseLandscapeDustupsLive(
        string? currentVideoId,
        PlaybackOrientation currentOrientation,
        IReadOnlyList<(string VideoId, PlaybackOrientation Orientation)> liveAlternatives)
    {
        if (!IsPlayableVideoId(currentVideoId) || currentOrientation != PlaybackOrientation.Portrait)
        {
            return currentVideoId;
        }

        foreach (var candidate in liveAlternatives)
        {
            if (candidate.Orientation != PlaybackOrientation.Landscape
                || !IsPlayableVideoId(candidate.VideoId)
                || string.Equals(candidate.VideoId, currentVideoId, StringComparison.Ordinal))
            {
                continue;
            }

            return candidate.VideoId;
        }

        return currentVideoId;
    }

    /// <summary>
    /// Player microformat width/height when present. Unknown when the page does not name both sizes.
    /// </summary>
    internal static PlaybackOrientation ReadPlaybackOrientation(string? html)
    {
        if (string.IsNullOrEmpty(html)
            || !TryReadPlayerPixels(html, out var width, out var height)
            || width <= 0
            || height <= 0)
        {
            return PlaybackOrientation.Unknown;
        }

        return width >= height ? PlaybackOrientation.Landscape : PlaybackOrientation.Portrait;
    }

    internal static bool IsDustupsRanchChannel(string? channelId) =>
        string.Equals(channelId, RecordedBroadcasts.DustupsRanchChannelId, StringComparison.Ordinal);

    /// <summary>
    /// The channel Streams page, when it is a real YouTube document. Null when the request failed
    /// or the body is only a consent or bot shell.
    /// </summary>
    internal static async Task<string?> TryFetchDocumentAsync(
        string url,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LiveLookupTimeout);
            using var response = await LiveLookup.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || !IsTrustedYouTubeResponse(response))
            {
                return null;
            }

            var html = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            return IsYouTubeDocument(html) ? html : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
        {
            return null;
        }
    }

    internal static bool IsCatalogChannelId(string? id) => IsValidChannelId(id);

    /// <summary>
    /// Switch only to a different live video. A failed request and an offline channel both leave the
    /// current player up so a blip does not replace a broadcast with the unavailable embed.
    /// </summary>
    internal static bool ShouldSwitchLiveBroadcast(string? showingVideoId, LiveBroadcastLookup lookup)
    {
        if (!lookup.Completed || string.IsNullOrEmpty(lookup.VideoId))
        {
            return false;
        }

        return !string.Equals(showingVideoId, lookup.VideoId, StringComparison.Ordinal);
    }

    /// <summary>
    /// Navigation looks the channel up again after the follow timer already found a broadcast.
    /// That second request can fail. Keep the id the follow just found, or the video already on
    /// screen, so a blip does not put the unavailable live_stream embed back up. A completed
    /// offline answer still wins: the broadcast ended between the two checks. A video id remembered
    /// for a different channel is ignored.
    /// </summary>
    internal static string? ChooseFollowedBroadcastVideoId(
        LiveBroadcastLookup lookup,
        string? showingVideoId,
        string? currentChannelId,
        string? justFoundChannelId,
        string? justFoundVideoId)
    {
        if (lookup.Completed)
        {
            return IsPlayableVideoId(lookup.VideoId) ? lookup.VideoId : null;
        }

        if (IsPlayableVideoId(showingVideoId))
        {
            return showingVideoId;
        }

        var sameChannel = !string.IsNullOrEmpty(currentChannelId)
            && string.Equals(currentChannelId, justFoundChannelId, StringComparison.Ordinal);
        return sameChannel && IsPlayableVideoId(justFoundVideoId) ? justFoundVideoId : null;
    }

    /// <summary>
    /// Channel id a navigation would look up, or null when this URL is not a channel live embed.
    /// This does not contact YouTube.
    /// </summary>
    internal static string? ChannelIdForLiveLookup(string? url, string? channelIdHint, bool muted, bool paused)
    {
        if (!TryResolve(url, muted, channelIdHint, out var target, out _, paused)
            || !string.Equals(target.Kind, "channel-live-embed", StringComparison.Ordinal))
        {
            return null;
        }

        return ExtractEmbedChannelId(target.Url) ?? (IsValidChannelId(channelIdHint) ? channelIdHint : null);
    }

    /// <summary>
    /// A lookup fetched before the navigation lock is usable only for the channel this navigation
    /// is still resolving. A different channel must not reuse it.
    /// </summary>
    internal static bool CanUsePreparedLiveLookup(string? currentChannelId, string? preparedChannelId, bool hasPrepared) =>
        hasPrepared
        && !string.IsNullOrEmpty(currentChannelId)
        && string.Equals(currentChannelId, preparedChannelId, StringComparison.Ordinal);

    /// <summary>
    /// The selection changed while the document fetch was in flight. Applying that result would
    /// put the previous stream back on screen.
    /// </summary>
    internal static bool IsStaleNavigationRequest(
        string? requestedUrl,
        string? requestedHint,
        string? urlNow,
        string? hintNow) =>
        !string.Equals(requestedUrl ?? string.Empty, urlNow ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(requestedHint ?? string.Empty, hintNow ?? string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// True when that catalog target is broadcasting now, false when the page loaded and it is not,
    /// and null when the check itself failed.
    /// A fixed video and a channel /live URL both use the watch document, not oEmbed.
    /// oEmbed returns success for a public recording that is not on air.
    /// </summary>
    internal static async Task<bool?> TryProbePlaybackAvailableAsync(
        string? url,
        string? channelId,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && TryExtractVideoId(uri, out var videoId))
        {
            return await TryProbeVideoAvailableAsync(videoId, cancellationToken).ConfigureAwait(false);
        }

        if (!IsValidChannelId(channelId))
        {
            return null;
        }

        var lookup = await LookupActiveLiveBroadcastAsync(channelId, cancellationToken).ConfigureAwait(false);
        if (!lookup.Completed)
        {
            return null;
        }

        return !string.IsNullOrEmpty(lookup.VideoId);
    }

    private static async Task<bool?> TryProbeVideoAvailableAsync(string videoId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await LiveLookup.GetAsync(
                "https://www.youtube.com/watch?v=" + videoId,
                cancellationToken).ConfigureAwait(false);
            if (!IsTrustedYouTubeResponse(response))
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                // 403 is how a block shows up. It is not proof that this video is offline.
                return code == 404 ? false : null;
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ClassifyListedPlayback(html, videoId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.IO.IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// A downloaded page is a live-broadcast answer only when it is a YouTube document.
    /// A consent or bot wall is a failed lookup, not an offline channel.
    /// </summary>
    internal static LiveBroadcastLookup ClassifyLiveDocument(string? html)
    {
        if (!IsYouTubeDocument(html))
        {
            return new LiveBroadcastLookup(false, null);
        }

        return new LiveBroadcastLookup(true, ReadActiveLiveVideoId(html));
    }

    /// <summary>
    /// True when this watch page's own video is on air. False when the document loaded and it is not.
    /// Null when the body is not a YouTube document.
    /// </summary>
    internal static bool? ClassifyListedPlayback(string? html, string videoId)
    {
        var lookup = ClassifyLiveDocument(html);
        if (!lookup.Completed)
        {
            return null;
        }

        return string.Equals(lookup.VideoId, videoId, StringComparison.Ordinal);
    }

    /// <summary>
    /// A player response is the page the live check can trust. ytInitialData alone is also present
    /// on a consent or soft-block shell, and that shell has no broadcast.
    /// </summary>
    internal static bool IsYouTubeDocument(string? html) =>
        !string.IsNullOrEmpty(html)
        && html.Contains("ytInitialPlayerResponse", StringComparison.Ordinal);

    /// <summary>
    /// The active broadcast is the canonical watch video only when that video's own
    /// videoDetails says it is on air. isLiveContent stays true after the stream becomes a recording.
    /// </summary>
    internal static string? ReadActiveLiveVideoId(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return null;
        }

        const string canonicalMarker = "rel=\"canonical\" href=\"https://www.youtube.com/watch?v=";
        var canonicalAt = html.IndexOf(canonicalMarker, StringComparison.Ordinal);
        if (canonicalAt < 0)
        {
            return null;
        }

        var idStart = canonicalAt + canonicalMarker.Length;
        if (idStart + 11 > html.Length)
        {
            return null;
        }

        var id = html.Substring(idStart, 11);
        if (!IsPlayableVideoId(id))
        {
            return null;
        }

        var next = idStart + 11 < html.Length ? html[idStart + 11] : '"';
        if (next is not ('"' or '&' or '?'))
        {
            return null;
        }

        var details = "\"videoDetails\":{\"videoId\":\"" + id + "\"";
        var detailsAt = html.IndexOf(details, StringComparison.Ordinal);
        if (detailsAt < 0)
        {
            return null;
        }

        var sliceLength = Math.Min(html.Length - detailsAt, 8_000);
        var slice = html.Substring(detailsAt, sliceLength);
        var end = slice.Length;
        var descriptionAt = slice.IndexOf("\"shortDescription\"", StringComparison.Ordinal);
        if (descriptionAt >= 0)
        {
            end = descriptionAt;
        }

        // The next videoDetails belongs to a different video. Its isLive flag is not this broadcast.
        var nextDetails = slice.IndexOf("\"videoDetails\"", "\"videoDetails\"".Length, StringComparison.Ordinal);
        if (nextDetails >= 0 && nextDetails < end)
        {
            end = nextDetails;
        }

        slice = slice.Substring(0, end);

        if (!slice.Contains("\"isLive\":true", StringComparison.Ordinal)
            && !slice.Contains("\"isLiveNow\":true", StringComparison.Ordinal))
        {
            return null;
        }

        return id;
    }

    private static async Task<string?> TryFindLandscapeDustupsLiveAsync(
        string channelId,
        string? currentVideoId,
        CancellationToken cancellationToken)
    {
        var streamsHtml = await TryFetchDocumentAsync(
            RecordedBroadcasts.StreamsPageUrl(channelId),
            cancellationToken).ConfigureAwait(false);
        var lives = RecordedBroadcasts.ReadLive(streamsHtml);
        if (!lives.Completed || lives.Videos.Count == 0)
        {
            return null;
        }

        var alternatives = new List<(string VideoId, PlaybackOrientation Orientation)>();
        foreach (var live in lives.Videos)
        {
            if (string.Equals(live.VideoId, currentVideoId, StringComparison.Ordinal))
            {
                continue;
            }

            // Cap how many other lives we probe so a busy Streams page cannot stall wallpaper.
            if (alternatives.Count >= 4)
            {
                break;
            }

            var page = await TryFetchDocumentAsync(
                "https://www.youtube.com/watch?v=" + live.VideoId,
                cancellationToken).ConfigureAwait(false);
            if (page is null
                || !string.Equals(ReadActiveLiveVideoId(page), live.VideoId, StringComparison.Ordinal))
            {
                continue;
            }

            var orientation = ReadPlaybackOrientation(page);
            alternatives.Add((live.VideoId, orientation));
            if (orientation == PlaybackOrientation.Landscape)
            {
                break;
            }
        }

        var preferred = ChooseLandscapeDustupsLive(
            currentVideoId,
            PlaybackOrientation.Portrait,
            alternatives);
        return string.Equals(preferred, currentVideoId, StringComparison.Ordinal) ? null : preferred;
    }

    private static bool TryReadPlayerPixels(string html, out int width, out int height)
    {
        width = 0;
        height = 0;
        var widthAt = html.IndexOf("\"widthPixels\":", StringComparison.Ordinal);
        var heightAt = html.IndexOf("\"heightPixels\":", StringComparison.Ordinal);
        if (widthAt < 0 || heightAt < 0)
        {
            return false;
        }

        return TryReadJsonInt(html, widthAt + "\"widthPixels\":".Length, out width)
            && TryReadJsonInt(html, heightAt + "\"heightPixels\":".Length, out height);
    }

    private static bool TryReadJsonInt(string html, int start, out int value)
    {
        value = 0;
        var i = start;
        while (i < html.Length && char.IsWhiteSpace(html[i]))
        {
            i++;
        }

        var end = i;
        while (end < html.Length && char.IsDigit(html[end]))
        {
            end++;
        }

        return end > i
            && int.TryParse(html.AsSpan(i, end - i), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    internal static string? ExtractEmbedChannelId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        return FirstValidChannelId(GetQueryValue(uri.Query, "channel"), ExtractChannelId(uri));
    }

    /// <summary>
    /// Headers a normal Edge document navigation sends. The channel /live lookup is HttpClient, not WebView2,
    /// and YouTube answers a bare client (Accept */*, no language, no client hints) with a bot wall.
    /// The runtime's own user agent is reduced (Chrome/157.0.0.0 Edg/157.0.0.0). A full build number in the
    /// Chrome token, or a GREASE brand that Chromium would never emit, is not a browser.
    /// </summary>
    internal static IReadOnlyList<(string Name, string Value)> BrowserDocumentHeaders()
    {
        var version = InstalledBrowserVersion();
        var major = int.Parse(version.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture);
        return
        [
            ("User-Agent", EdgeDocumentUserAgent(version)),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*;q=0.8"),
            ("Accept-Language", "en-US,en;q=0.9"),
            ("Upgrade-Insecure-Requests", "1"),
            ("Sec-Fetch-Dest", "document"),
            ("Sec-Fetch-Mode", "navigate"),
            ("Sec-Fetch-Site", "none"),
            ("Sec-Fetch-User", "?1"),
            ("sec-ch-ua", EdgeClientHintBrands(major)),
            ("sec-ch-ua-mobile", "?0"),
            ("sec-ch-ua-platform", "\"Windows\"")
        ];
    }

    /// <summary>
    /// Edge freezes both product tokens at major.0.0.0. The full runtime version stays out of the header.
    /// </summary>
    internal static string EdgeDocumentUserAgent(string version)
    {
        var reduced = version.Split('.')[0] + ".0.0.0";
        return $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{reduced} Safari/537.36 Edg/{reduced}";
    }

    /// <summary>
    /// Chromium's GREASE brand and the stable brand permutation from user_agent_utils.cc.
    /// The seed is the major version, so the header changes when the runtime updates.
    /// </summary>
    internal static string EdgeClientHintBrands(int major)
    {
        string[] greaseChars = [" ", "(", ":", "-", ".", "/", ")", ";", "=", "?", "_"];
        string[] greaseVersions = ["8", "99", "24"];
        var greaseBrand = "Not"
            + greaseChars[major % greaseChars.Length]
            + "A"
            + greaseChars[(major + 1) % greaseChars.Length]
            + "Brand";
        var greaseVersion = greaseVersions[major % greaseVersions.Length];
        (string Brand, string Version)[] brands =
        [
            (greaseBrand, greaseVersion),
            ("Chromium", major.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("Microsoft Edge", major.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ];
        int[][] orders =
        [
            [0, 1, 2],
            [0, 2, 1],
            [1, 0, 2],
            [1, 2, 0],
            [2, 0, 1],
            [2, 1, 0]
        ];
        var order = orders[major % orders.Length];
        var shuffled = new (string Brand, string Version)[brands.Length];
        for (var i = 0; i < brands.Length; i++)
        {
            shuffled[order[i]] = brands[i];
        }

        return string.Join(", ", shuffled.Select(brand => $"\"{brand.Brand}\";v=\"{brand.Version}\""));
    }

    internal static bool TryApplyBrowserDocumentHeaders(HttpRequestHeaders headers)
    {
        var applied = true;
        foreach (var (name, value) in BrowserDocumentHeaders())
        {
            if (!headers.TryAddWithoutValidation(name, value))
            {
                applied = false;
            }
        }

        return applied;
    }

    private static string InstalledBrowserVersion()
    {
        try
        {
            var reported = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (!string.IsNullOrWhiteSpace(reported))
            {
                var match = Regex.Match(reported, @"\d+\.\d+\.\d+\.\d+");
                if (match.Success)
                {
                    return match.Value;
                }
            }
        }
        catch (Exception)
        {
            // The runtime lookup is best-effort. A fixed Edge-shaped version still beats a bare client.
        }

        return "131.0.6778.0";
    }

    private static HttpClient CreateLiveLookup()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false
        })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        TryApplyBrowserDocumentHeaders(client.DefaultRequestHeaders);
        return client;
    }

    /// <summary>
    /// Allowlist for the WebView2 main page. HTTPS only. The player shell, YouTube, and the
    /// Google account hosts YouTube redirects through. Media hosts are not a main page.
    /// </summary>
    public static bool IsAllowedWebViewNavigation(string? uriString) =>
        IsAllowedWebViewNavigation(uriString, childFrame: false);

    /// <summary>
    /// A child frame may also load YouTube's video and image hosts. The main page may not.
    /// </summary>
    internal static bool IsAllowedWebViewNavigation(string? uriString, bool childFrame)
    {
        if (string.IsNullOrWhiteSpace(uriString))
        {
            return false;
        }

        if (string.Equals(uriString, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (IsPlayerShellNavigation(uri))
        {
            return !childFrame;
        }

        var host = uri.Host.ToLowerInvariant();
        if (IsYouTubeHost(host) || host is "accounts.google.com" or "consent.google.com")
        {
            return true;
        }

        return childFrame && IsYouTubeMediaHost(host);
    }

    /// <summary>
    /// Host only. A playback URL or a blocked redirect can carry a token in the query, and that must not land in the log.
    /// </summary>
    internal static string HostForLog(string? uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString))
        {
            return "(none)";
        }

        if (Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
        {
            if (!string.IsNullOrEmpty(uri.Host))
            {
                return uri.Host;
            }

            return string.IsNullOrEmpty(uri.Scheme) ? "(unparsed)" : uri.Scheme;
        }

        var scheme = uriString.IndexOf(':');
        return scheme > 0 && scheme <= 16 ? uriString[..scheme] : "(unparsed)";
    }

    /// <summary>A lookup body counts only when the final response is still an HTTPS YouTube document.</summary>
    internal static bool IsTrustedYouTubeDocumentUri(Uri? uri) =>
        uri is not null
        && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && IsYouTubeHost(uri.Host);

    private static bool IsTrustedYouTubeResponse(HttpResponseMessage response) =>
        IsTrustedYouTubeDocumentUri(response.RequestMessage?.RequestUri);

    private static bool IsYouTubeMediaHost(string host) =>
        HasDnsSuffix(host, ".googlevideo.com")
        || HasDnsSuffix(host, ".ytimg.com")
        || HasDnsSuffix(host, ".ggpht.com")
        || HasDnsSuffix(host, ".googleapis.com")
        || HasDnsSuffix(host, ".gstatic.com");

    private static bool HasDnsSuffix(string host, string suffix) =>
        host.Length > suffix.Length && host.EndsWith(suffix, StringComparison.Ordinal);

    public static bool TryExtractVideoId(Uri uri, out string videoId)
    {
        videoId = string.Empty;
        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (host is "youtu.be" or "www.youtu.be")
        {
            var id = segments.FirstOrDefault();
            if (IsPlayableVideoId(id))
            {
                videoId = id!;
                return true;
            }

            return false;
        }

        var fromQuery = GetQueryValue(uri.Query, "v");
        if (IsPlayableVideoId(fromQuery))
        {
            videoId = fromQuery!;
            return true;
        }

        if (segments.Length >= 2)
        {
            var head = segments[0].ToLowerInvariant();
            if (head is "embed" or "shorts" or "v" or "live")
            {
                if (IsPlayableVideoId(segments[1]))
                {
                    videoId = segments[1];
                    return true;
                }
            }
        }

        return false;
    }

    public static string? ExtractChannelId(Uri uri)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length >= 2 &&
            string.Equals(segments[0], "channel", StringComparison.OrdinalIgnoreCase) &&
            IsValidChannelId(segments[1]))
        {
            return segments[1];
        }

        return null;
    }

    public static bool LooksLikeChannelLiveOrChannelHome(Uri uri)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return false;
        }

        if (segments.Length >= 2 &&
            string.Equals(segments[^1], "live", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (segments[0].StartsWith('@'))
        {
            return true;
        }

        return segments[0] is "c" or "user" or "channel";
    }

    private static bool TryNormalizeYouTubeUri(string input, out Uri uri, out string error)
    {
        uri = null!;
        error = string.Empty;

        var raw = input.Trim();
        if (raw.Contains('\0', StringComparison.Ordinal) ||
            raw.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            error = "Unsupported or unsafe URL scheme.";
            return false;
        }

        if (!raw.Contains("://", StringComparison.Ordinal))
        {
            raw = "https://" + raw;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            error = "Not a valid http(s) URL.";
            return false;
        }

        if (!IsYouTubeHost(parsed.Host))
        {
            error = "Only YouTube watch/live/embed/shorts/youtu.be/channel URLs are supported in this MVP.";
            return false;
        }

        var builder = new UriBuilder(parsed)
        {
            Scheme = "https",
            Port = -1,
            Fragment = string.Empty
        };
        uri = builder.Uri;
        return true;
    }

    private static string BuildLivePageUrl(Uri uri, bool muted, bool paused)
    {
        var builder = new UriBuilder(uri)
        {
            Scheme = "https",
            Port = -1,
            Fragment = string.Empty
        };

        var mute = muted ? "1" : "0";
        var autoplay = paused ? "0" : "1";
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(uri.Query))
        {
            foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var name = part.Split('=')[0];
                if (name is "autoplay" or "mute")
                {
                    continue;
                }

                parts.Add(part);
            }
        }

        parts.Add($"autoplay={autoplay}");
        parts.Add($"mute={mute}");
        builder.Query = string.Join('&', parts);
        return builder.Uri.ToString();
    }

    private static string? FirstValidChannelId(params string?[] candidates)
    {
        foreach (var c in candidates)
        {
            if (IsValidChannelId(c))
            {
                return c;
            }
        }

        return null;
    }

    private static string CanonicalYouTubeHost(string host)
    {
        host = host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal))
        {
            host = host[4..];
        }

        return host is "m.youtube.com" or "music.youtube.com" or "youtube-nocookie.com"
            ? "youtube.com"
            : host;
    }

    private static string CanonicalPathSegment(string segment)
    {
        if (IsPlayableVideoId(segment) || IsValidChannelId(segment))
        {
            return segment;
        }

        return segment.ToLowerInvariant();
    }

    /// <summary>
    /// A channel root and that channel's /live URL are the same wallpaper target.
    /// </summary>
    private static string ChannelPathForMatch(string[] segments)
    {
        if (segments.Length == 0)
        {
            return "/";
        }

        var path = "/" + string.Join('/', segments);
        var alreadyLive = string.Equals(segments[^1], "live", StringComparison.Ordinal);
        var channelRoot = segments.Length == 1 && segments[0].StartsWith('@')
            || (segments.Length == 2 && segments[0] is "c" or "user")
            || (segments.Length == 2 && segments[0] == "channel" && IsValidChannelId(segments[1]));
        if (!alreadyLive && channelRoot)
        {
            path += "/live";
        }

        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static string CanonicalIdentityQuery(string query)
    {
        var channel = GetQueryValue(query, "channel");
        return IsValidChannelId(channel) ? "?channel=" + channel : string.Empty;
    }

    private static bool IsPlayerShellNavigation(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, PlayerShellHost, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.AbsolutePath, "/player.html", StringComparison.OrdinalIgnoreCase);

    private static bool IsYouTubeHost(string host)
    {
        host = host.ToLowerInvariant();
        return host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com"
               or "youtu.be" or "www.youtu.be" or "youtube-nocookie.com" or "www.youtube-nocookie.com"
               || host.EndsWith(".youtube.com", StringComparison.Ordinal);
    }

    private static string? GetQueryValue(string query, string key)
    {
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        var trimmed = query.StartsWith('?') ? query[1..] : query;
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var name = eq >= 0 ? part[..eq] : part;
            // A saved or pasted URL can contain a broken % sequence. That is a bad parameter,
            // not a reason to throw out of startup or the URL dialog.
            if (!TryUnescapeQuery(name, out var decodedName)
                || !string.Equals(decodedName, key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (eq < 0)
            {
                return string.Empty;
            }

            if (!TryUnescapeQuery(part[(eq + 1)..], out var decodedValue))
            {
                continue;
            }

            return decodedValue;
        }

        return null;
    }

    private static bool TryUnescapeQuery(string value, out string decoded)
    {
        try
        {
            decoded = Uri.UnescapeDataString(value);
            return true;
        }
        catch (UriFormatException)
        {
            decoded = string.Empty;
            return false;
        }
    }

    private static bool IsValidVideoId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && VideoIdRegex.IsMatch(id);

    /// <summary>
    /// Video ids are 11 characters, and so are the reserved embed tokens "live_stream" and "videoseries".
    /// </summary>
    private static bool IsPlayableVideoId(string? id) =>
        IsValidVideoId(id) && !IsReservedEmbedToken(id);

    private static bool IsReservedEmbedToken(string? id) =>
        string.Equals(id, "live_stream", StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, "videoseries", StringComparison.OrdinalIgnoreCase);

    private static bool IsLiveStreamEmbedPath(Uri uri)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2
               && string.Equals(segments[0], "embed", StringComparison.OrdinalIgnoreCase)
               && string.Equals(segments[1], "live_stream", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidChannelId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ChannelIdRegex.IsMatch(id!);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant)]
    private static partial Regex VideoIdPattern();

    [GeneratedRegex(@"^UC[\w-]{22}$", RegexOptions.CultureInvariant)]
    private static partial Regex ChannelIdPattern();
}
