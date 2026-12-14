using System.IO;
using System.Text.RegularExpressions;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Navigation rules for the read-only YouTube live chat window.
/// The page is YouTube's own chat document. This policy only decides which
/// top-level and frame navigations the app will allow.
/// </summary>
internal static partial class LiveChatPolicy
{
    internal const string UserDataFolderName = "WebView2Chat";

    internal const string ProfileName = "LiveChat";

    internal const string MenuCaption = "Show live chat";

    internal const string HideMenuCaption = "Hide live chat";

    internal static string MenuCaptionFor(bool shown) => shown ? HideMenuCaption : MenuCaption;

    internal const string ChatLoadFailedStatus = "Live chat could not load.";

    internal const string WindowTitle = "Live chat";

    /// <summary>
    /// Separate user-data folder from the wallpaper player profile.
    /// </summary>
    internal static string UserDataFolder() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            UserDataFolderName);

    /// <summary>
    /// Creation properties for the chat control. Apply these before the window is shown
    /// so an implicit initialization uses the chat folder and the LiveChat profile.
    /// </summary>
    internal static Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties CreateChatCreationProperties()
    {
        var folder = UserDataFolder();
        Directory.CreateDirectory(folder);
        return new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
        {
            UserDataFolder = folder,
            ProfileName = ProfileName,
            IsInPrivateModeEnabled = false
        };
    }

    internal static bool IsCurrentChatRequest(int request, int current) => request == current;

    internal static readonly TimeSpan ChatLookupRetryDelay = TimeSpan.FromSeconds(30);

    internal static bool AcceptsChatCompletion(ulong? pendingNavigationId, ulong completedNavigationId) =>
        pendingNavigationId is ulong pending && pending == completedNavigationId;

    /// <summary>
    /// Remember a completion that belongs to the current allowed load, including a redirect
    /// whose navigation id differs from the id last recorded. An older load is left out.
    /// </summary>
    internal static bool AcceptsCurrentChatCompletion(
        int pendingRequest,
        int currentRequest,
        ulong completedNavigationId,
        IReadOnlyCollection<ulong> startedNavigationIds,
        ulong? firstNavigationId,
        string? pendingUrl,
        string? completedSource)
    {
        if (!IsCurrentChatRequest(pendingRequest, currentRequest) || string.IsNullOrEmpty(pendingUrl))
        {
            return false;
        }

        if (startedNavigationIds.Contains(completedNavigationId))
        {
            return true;
        }

        return firstNavigationId is ulong first
            && completedNavigationId >= first
            && IsRedirectOfPendingChat(pendingUrl, completedSource);
    }

    /// <summary>
    /// True when a starting navigation is the current chat URL or an allowed continuation of it.
    /// </summary>
    internal static bool BelongsToPendingChatLoad(string? pendingUrl, string? startingUri)
    {
        if (string.IsNullOrEmpty(pendingUrl) || string.IsNullOrEmpty(startingUri))
        {
            return false;
        }

        if (string.Equals(startingUri, pendingUrl, StringComparison.Ordinal))
        {
            return true;
        }

        return IsRedirectOfPendingChat(pendingUrl, startingUri);
    }

    /// <summary>
    /// A failed lookup keeps the last video only when it belongs to this channel and playback.
    /// A video from another channel or playback is not served as the current video.
    /// </summary>
    internal static string? ChatVideoAfterFailedLookup(
        string? channelId,
        string? playbackKey,
        string? lastKnownChannelId = null,
        string? lastKnownVideoId = null,
        string? lastKnownPlaybackKey = null) =>
        LastKnownChatVideoId(channelId, lastKnownChannelId, lastKnownVideoId, playbackKey, lastKnownPlaybackKey);

    /// <summary>
    /// Last live video remembered for this channel and playback.
    /// </summary>
    internal static string? LastKnownChatVideoId(
        string? channelId,
        string? lastKnownChannelId,
        string? lastKnownVideoId,
        string? playbackKey = null,
        string? lastKnownPlaybackKey = null)
    {
        if (string.IsNullOrEmpty(channelId)
            || !string.Equals(channelId, lastKnownChannelId, StringComparison.Ordinal)
            || !IsPlayableVideoId(lastKnownVideoId))
        {
            return null;
        }

        if (playbackKey is not null
            && !string.Equals(playbackKey, lastKnownPlaybackKey, StringComparison.Ordinal))
        {
            return null;
        }

        return lastKnownVideoId;
    }

    /// <summary>Playback identity used with a kept chat video.</summary>
    internal static string ChatPlaybackKey(string? selectedStreamId, string? lastUrl, string? followedChannelId) =>
        (selectedStreamId ?? string.Empty) + "\n" + (lastUrl ?? string.Empty) + "\n" + (followedChannelId ?? string.Empty);

    /// <summary>The live or replay page remembered with a kept video.</summary>
    internal static bool ReplayForKeptChatVideo(bool kept, bool rememberedReplay, bool currentReplay) =>
        kept ? rememberedReplay : currentReplay;

    /// <summary>Remove only the completed navigation id. Other unfinished ids for this load stay.</summary>
    internal static void DropCompletedNavigationIds(ISet<ulong> startedNavigationIds, ulong completedNavigationId) =>
        startedNavigationIds.Remove(completedNavigationId);

    private static bool IsRedirectOfPendingChat(string pendingUrl, string? candidate)
    {
        if (!IsAllowedNavigation(candidate)
            || string.Equals(candidate, "about:blank", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(pendingUrl, UriKind.Absolute, out var pending)
            || !Uri.TryCreate(candidate, UriKind.Absolute, out var current))
        {
            return false;
        }

        if (!string.Equals(ChatPath(pending.AbsolutePath), ChatPath(current.AbsolutePath), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var pendingVideo = QueryVideoId(pending.Query);
        var currentVideo = QueryVideoId(current.Query);
        return currentVideo is null
            || pendingVideo is null
            || string.Equals(pendingVideo, currentVideo, StringComparison.Ordinal);
    }

    private static string ChatPath(string path)
    {
        if (path.EndsWith("/", StringComparison.Ordinal) && path.Length > 1)
        {
            return path[..^1];
        }

        return path;
    }

    private static string? QueryVideoId(string query)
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
            if (!TryDecode(name, out var decodedName)
                || !string.Equals(decodedName, "v", StringComparison.OrdinalIgnoreCase)
                || eq < 0
                || !TryDecode(part[(eq + 1)..], out var value))
            {
                continue;
            }

            return value;
        }

        return null;
    }

    internal static bool ShouldRetryChatLookup(DateTimeOffset? failedAt, DateTimeOffset now) =>
        failedAt is null || now - failedAt.Value >= ChatLookupRetryDelay;

    internal static bool ShouldSkipChatNavigation(string? shownUrl, string? requestedUrl)
    {
        if (string.IsNullOrEmpty(shownUrl) || string.IsNullOrEmpty(requestedUrl))
        {
            return false;
        }

        if (string.Equals(shownUrl, requestedUrl, StringComparison.Ordinal))
        {
            return true;
        }

        return SameChatVideo(shownUrl, requestedUrl);
    }

    /// <summary>
    /// The same chat video is already showing, even if a redirect changed the query.
    /// A different video still loads its own chat document.
    /// </summary>
    internal static bool SameChatVideo(string? shownUrl, string? requestedUrl)
    {
        if (!IsAllowedNavigation(shownUrl)
            || !IsAllowedNavigation(requestedUrl)
            || string.Equals(shownUrl, "about:blank", StringComparison.OrdinalIgnoreCase)
            || string.Equals(requestedUrl, "about:blank", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(shownUrl, UriKind.Absolute, out var shown)
            || !Uri.TryCreate(requestedUrl, UriKind.Absolute, out var requested))
        {
            return false;
        }

        if (!string.Equals(ChatPath(shown.AbsolutePath), ChatPath(requested.AbsolutePath), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var shownVideo = QueryVideoId(shown.Query);
        var requestedVideo = QueryVideoId(requested.Query);
        return shownVideo is not null
            && requestedVideo is not null
            && string.Equals(shownVideo, requestedVideo, StringComparison.Ordinal);
    }

    internal static bool ShouldRememberShownUrl(bool navigationSucceeded, string? source) =>
        navigationSucceeded
        && !string.IsNullOrWhiteSpace(source)
        && !string.Equals(source, "about:blank", StringComparison.OrdinalIgnoreCase)
        && IsAllowedNavigation(source);

    /// <summary>
    /// Blank only a completed navigation that left the allow-list.
    /// A failed load or an empty source leaves the current page alone.
    /// </summary>
    internal static bool ShouldBlankAfterNavigation(bool navigationSucceeded, string? source)
    {
        if (!navigationSucceeded || string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        if (string.Equals(source, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (IsAllowedSignInNavigation(source))
        {
            return false;
        }

        return !IsAllowedNavigation(source);
    }

    /// <summary>
    /// The chat document may open Google sign-in, and the YouTube page that returns from it.
    /// Other YouTube pages stay closed.
    /// </summary>
    internal static bool IsAllowedChatDocumentNavigation(string? uriString) =>
        IsAllowedNavigation(uriString) || IsAllowedSignInNavigation(uriString);

    /// <summary>
    /// HTTPS sign-in pages used by the Sign in to chat link.
    /// </summary>
    internal static bool IsAllowedSignInNavigation(string? uriString)
    {
        if (!TryCreateSecureUri(uriString, out var uri))
        {
            return false;
        }

        var host = uri.IdnHost;
        if (host.EndsWith(".", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(host, "accounts.google.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "accounts.youtube.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "consent.google.com", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.Equals(host, "youtube.com", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(host, "www.youtube.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var path = uri.AbsolutePath;
        return path.StartsWith("/signin", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/accounts/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A sign-in page that asks to close its window should return to the chat page.
    /// The chat window itself stays open. Other pages do not reload chat this way.
    /// </summary>
    internal static bool ShouldReturnToChatAfterWindowClose(string? currentSource, string? chatUrl) =>
        IsAllowedSignInNavigation(currentSource)
        && IsAllowedNavigation(chatUrl)
        && !string.Equals(chatUrl, "about:blank", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The chat URL to show again after sign-in asks to close. The shown chat URL is preferred.
    /// </summary>
    internal static string? ChatUrlAfterSignInClose(string? shownUrl, string? pendingUrl)
    {
        if (IsAllowedNavigation(shownUrl)
            && !string.Equals(shownUrl, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return shownUrl;
        }

        if (IsAllowedNavigation(pendingUrl)
            && !string.Equals(pendingUrl, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return pendingUrl;
        }

        return null;
    }

    /// <summary>
    /// After a successful chat sign-in, Google can continue to the account page.
    /// That page is the success step, and chat should return instead of staying there.
    /// </summary>
    internal static bool IsSignInCompletionNavigation(string? uriString)
    {
        if (!TryCreateSecureUri(uriString, out var uri))
        {
            return false;
        }

        var host = uri.IdnHost;
        if (host.EndsWith(".", StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(host, "myaccount.google.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A finished sign-in that leaves for the account page should show the live chat again.
    /// The chat window stays open. Other pages do not return this way.
    /// </summary>
    internal static bool ShouldReturnToChatAfterSignInCompletion(
        string? currentSource,
        string? nextUri,
        string? chatUrl) =>
        IsAllowedSignInNavigation(currentSource)
        && IsSignInCompletionNavigation(nextUri)
        && IsAllowedNavigation(chatUrl)
        && !string.Equals(chatUrl, "about:blank", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The YouTube sign-in return address carried by a Google sign-in page.
    /// Only a YouTube sign-in address is kept, so the later handoff stays on that page.
    /// </summary>
    internal static string? YouTubeSignInContinueUrl(string? uriString)
    {
        if (!IsAllowedSignInNavigation(uriString) || !TryCreateSecureUri(uriString, out var uri))
        {
            return null;
        }

        var continued = QueryValue(uri.Query, "continue");
        if (continued is null || !IsYouTubeSignInReturn(continued))
        {
            return null;
        }

        return continued;
    }

    /// <summary>
    /// The YouTube sign-in page that returns to chat after the YouTube session is set.
    /// </summary>
    internal static string? YouTubeSignInReturnUrl(string? continueUrl, string? chatUrl)
    {
        if (IsYouTubeSignInReturn(continueUrl))
        {
            return continueUrl;
        }

        if (IsAllowedNavigation(chatUrl)
            && !string.Equals(chatUrl, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return "https://www.youtube.com/signin?action_handle_signin=true&next=" + Uri.EscapeDataString(chatUrl!);
        }

        return null;
    }

    /// <summary>
    /// After Google sign-in finishes, YouTube still has to set its own session.
    /// This address starts that handoff and returns to the chat page afterward.
    /// </summary>
    internal static string? YouTubeSignInHandoffUrl(string? continueUrl, string? chatUrl)
    {
        var next = YouTubeSignInReturnUrl(continueUrl, chatUrl);
        if (next is null)
        {
            return null;
        }

        var handoff = "https://accounts.google.com/ServiceLogin?service=youtube&passive=true&continue="
            + Uri.EscapeDataString(next);
        return IsAllowedSignInNavigation(handoff) ? handoff : null;
    }

    /// <summary>
    /// The first finished Google sign-in still needs the YouTube session handoff.
    /// A later finish returns to chat so that handoff cannot start again.
    /// </summary>
    internal static bool ShouldFinishYouTubeSignIn(
        string? currentSource,
        string? nextUri,
        string? chatUrl,
        bool handoffAlreadyStarted) =>
        !handoffAlreadyStarted
        && ShouldReturnToChatAfterSignInCompletion(currentSource, nextUri, chatUrl);

    /// <summary>
    /// If the YouTube handoff itself continues to the account page, open the YouTube sign-in return once.
    /// </summary>
    internal static bool ShouldOpenYouTubeSignInReturn(
        string? currentSource,
        string? nextUri,
        string? chatUrl,
        int handoffStep) =>
        handoffStep == 1
        && ShouldReturnToChatAfterSignInCompletion(currentSource, nextUri, chatUrl);

    private static bool IsYouTubeSignInReturn(string? uriString)
    {
        if (!IsAllowedSignInNavigation(uriString) || !TryCreateSecureUri(uriString, out var uri))
        {
            return false;
        }

        var host = uri.IdnHost;
        return (string.Equals(host, "youtube.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "www.youtube.com", StringComparison.OrdinalIgnoreCase))
            && uri.AbsolutePath.StartsWith("/signin", StringComparison.OrdinalIgnoreCase);
    }

    private static string? QueryValue(string query, string name)
    {
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        var trimmed = query.StartsWith('?') ? query[1..] : query;
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = eq >= 0 ? part[..eq] : part;
            if (!TryDecode(key, out var decodedKey)
                || !string.Equals(decodedKey, name, StringComparison.OrdinalIgnoreCase)
                || eq < 0
                || !TryDecode(part[(eq + 1)..], out var value)
                || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            return value;
        }

        return null;
    }

    /// <summary>
    /// Sign-in is returning to the live chat page. That first load can still show the signed-out login prompt.
    /// </summary>
    internal static bool SignInIsReturningToChat(string? currentSource, string? nextUri) =>
        IsAllowedSignInNavigation(currentSource)
        && IsAllowedNavigation(nextUri)
        && !string.Equals(nextUri, "about:blank", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// After sign-in returns to chat, load that chat page once more so the finished login is visible.
    /// </summary>
    internal static bool ShouldReloadChatAfterSignInReturn(bool reloadPending, string? completedSource) =>
        reloadPending
        && IsAllowedNavigation(completedSource)
        && !string.Equals(completedSource, "about:blank", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Frames on the sign-in page may load the Google sign-in hosts.
    /// </summary>
    internal static bool IsAllowedSignInFrame(string? uriString)
    {
        if (string.Equals(uriString, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IsAllowedSignInNavigation(uriString);
    }

    private static bool TryCreateSecureUri(string? uriString, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(uriString)
            || uriString.Contains('\\', StringComparison.Ordinal)
            || uriString.Contains('\0', StringComparison.Ordinal)
            || !Uri.TryCreate(uriString, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || (!parsed.IsDefaultPort && parsed.Port != 443))
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>
    /// Channel id to look up when chat has no video id yet. Null when playback is not a channel live.
    /// </summary>
    internal static string? ChannelIdForChatLookup(
        bool noLiveStream,
        bool unavailable,
        string? followedVideoId,
        string? followedChannelId,
        string? lastUrl,
        string? channelIdHint,
        bool muted,
        bool paused)
    {
        if (noLiveStream || unavailable || IsPlayableVideoId(followedVideoId))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(followedChannelId) && YouTubeUrlHelper.IsCatalogChannelId(followedChannelId))
        {
            return followedChannelId;
        }

        return YouTubeUrlHelper.ChannelIdForLiveLookup(lastUrl, channelIdHint, muted, paused);
    }

    internal static bool IsPlayableVideoId(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && VideoIdPattern().IsMatch(id)
        && !string.Equals(id, "live_stream", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(id, "videoseries", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Chat URL for the current video. Recordings use YouTube's chat replay page.
    /// Returns null when the id is not a playable video id.
    /// </summary>
    internal static string? BuildChatUrl(string? videoId, bool replay)
    {
        if (!IsPlayableVideoId(videoId))
        {
            return null;
        }

        var path = replay ? "live_chat_replay" : "live_chat";
        // theme=dark asks YouTube for its own dark chat appearance so light text is readable.
        return "https://www.youtube.com/" + path + "?v=" + videoId + "&is_popout=1&theme=dark";
    }

    /// <summary>
    /// Video id for the stream that is playing. Channel lives use the followed broadcast id.
    /// A watch URL supplies its own id when no followed broadcast is set.
    /// </summary>
    internal static string? ResolveChatVideoId(
        bool noLiveStream,
        bool unavailable,
        string? followedVideoId,
        string? lastUrl)
    {
        if (noLiveStream || unavailable)
        {
            return null;
        }

        if (IsPlayableVideoId(followedVideoId))
        {
            return followedVideoId;
        }

        if (string.IsNullOrWhiteSpace(lastUrl))
        {
            return null;
        }

        var raw = lastUrl.Trim();
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            && !Uri.TryCreate("https://" + raw, UriKind.Absolute, out uri))
        {
            return null;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return null;
        }

        return YouTubeUrlHelper.TryExtractVideoId(uri, out var id) && IsPlayableVideoId(id) ? id : null;
    }

    /// <summary>
    /// Child frames stay on the same chat paths as the chat document.
    /// Other YouTube or Google paths stay closed.
    /// </summary>
    internal static bool IsAllowedFrameNavigation(string? uriString) => IsAllowedNavigation(uriString);

    /// <summary>
    /// HTTPS only, on youtube.com or www.youtube.com, and only the live chat paths.
    /// youtube-nocookie.com is not required for a direct live_chat navigation, so it stays blocked.
    /// about:blank is allowed for the empty document before the first chat navigation.
    /// </summary>
    internal static bool IsAllowedNavigation(string? uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString))
        {
            return false;
        }

        if (string.Equals(uriString, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (uriString.Contains('\\', StringComparison.Ordinal)
            || uriString.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        if (!Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) || (!uri.IsDefaultPort && uri.Port != 443))
        {
            return false;
        }

        var host = uri.IdnHost;
        if (host.EndsWith(".", StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(host, "youtube.com", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(host, "www.youtube.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!IsChatPath(uri.AbsolutePath))
        {
            return false;
        }

        return QueryVideoIdIsAcceptable(uri.Query);
    }

    private static bool IsChatPath(string path)
    {
        if (path.EndsWith("/", StringComparison.Ordinal) && path.Length > 1)
        {
            path = path[..^1];
        }

        return string.Equals(path, "/live_chat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/live_chat_replay", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A missing v is allowed so an internal chat redirect can continue.
    /// A present v must be one playable video id.
    /// </summary>
    private static bool QueryVideoIdIsAcceptable(string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        var trimmed = query.StartsWith('?') ? query[1..] : query;
        string? found = null;
        var seen = 0;
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var name = eq >= 0 ? part[..eq] : part;
            if (!TryDecode(name, out var decodedName)
                || !string.Equals(decodedName, "v", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            seen++;
            if (eq < 0 || !TryDecode(part[(eq + 1)..], out found))
            {
                return false;
            }
        }

        if (seen == 0)
        {
            return true;
        }

        return seen == 1 && IsPlayableVideoId(found);
    }

    private static bool TryDecode(string value, out string decoded)
    {
        try
        {
            decoded = Uri.UnescapeDataString(value.Replace('+', ' '));
            return decoded.IndexOfAny(['\0', '\r', '\n']) < 0;
        }
        catch (UriFormatException)
        {
            decoded = string.Empty;
            return false;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant)]
    private static partial Regex VideoIdPattern();
}
