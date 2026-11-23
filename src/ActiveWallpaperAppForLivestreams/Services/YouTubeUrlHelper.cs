using System.Text.RegularExpressions;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

public static partial class YouTubeUrlHelper
{
    private static readonly Regex VideoIdRegex = VideoIdPattern();
    private static readonly Regex ChannelIdRegex = ChannelIdPattern();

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
        // Do not set origin= here. This WebView loads the embed as the top-level document,
        // and a mismatched origin makes YouTube refuse playback.
        var common =
            $"autoplay={autoplay}&mute={mute}&controls=0&rel=0&modestbranding=1&playsinline=1&enablejsapi=1";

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
    /// Allowlist for WebView2 navigations (playback + blank). Rejects file/javascript and unrelated hosts.
    /// </summary>
    public static bool IsAllowedWebViewNavigation(string? uriString)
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

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        return IsYouTubeHost(host)
               || host.EndsWith(".googlevideo.com", StringComparison.Ordinal)
               || host.EndsWith(".ytimg.com", StringComparison.Ordinal)
               || host.EndsWith(".ggpht.com", StringComparison.Ordinal)
               || host.EndsWith(".googleapis.com", StringComparison.Ordinal)
               || host.EndsWith(".gstatic.com", StringComparison.Ordinal)
               // Consent / accounts redirects sometimes used by YouTube embed playback.
               || host is "accounts.google.com" or "consent.google.com";
    }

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
            if (!string.Equals(Uri.UnescapeDataString(name), key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return eq >= 0 ? Uri.UnescapeDataString(part[(eq + 1)..]) : string.Empty;
        }

        return null;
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
