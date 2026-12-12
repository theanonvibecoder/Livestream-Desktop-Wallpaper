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

    internal const string WindowTitle = "Live chat";

    /// <summary>
    /// Separate user-data folder from the wallpaper player profile.
    /// </summary>
    internal static string UserDataFolder() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            UserDataFolderName);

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
        return "https://www.youtube.com/" + path + "?v=" + videoId + "&is_popout=1";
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

        if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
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
