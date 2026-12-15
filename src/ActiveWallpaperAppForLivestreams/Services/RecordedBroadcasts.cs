using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Recent completed livestreams from Shaun Overton's Dustups Ranch channel.
/// Other catalog channels are live only. Links only: the video stays on YouTube.
/// </summary>
internal static partial class RecordedBroadcasts
{
    internal const int MaxPerChannel = 8;
    internal const string IdPrefix = "recording:";

    /// <summary>
    /// Shaun Overton's Dustups Ranch channel, @dustupstexas.
    /// Pre-recorded lists this channel only. Do not add another channel without an explicit request.
    /// </summary>
    internal const string DustupsRanchChannelId = "UCuH95ifiMkXSCEj5TEdc_Cw";

    /// <summary>One Streams page at a time, and not on the live-check cadence.</summary>
    internal static readonly TimeSpan LookupGap = TimeSpan.FromMinutes(3);

    /// <summary>A finished Streams page does not need another look until the next day-part.</summary>
    internal static readonly TimeSpan RecheckInterval = TimeSpan.FromHours(12);

    /// <summary>A failed page is not proof the channel has no recordings.</summary>
    internal static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(30);

    /// <summary>Let the playing stream's own lookup and the first live sweep start first.</summary>
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(45);

    internal readonly record struct Video(string VideoId, string Title);

    internal readonly record struct ParseResult(bool Completed, IReadOnlyList<Video> Videos);

    internal readonly record struct ChannelSlot(string ChannelId, string Name, string CategoryName, int Index);

    internal sealed class MenuChannel
    {
        public required string CategoryName { get; init; }

        public required string ChannelName { get; init; }

        public required IReadOnlyList<CatalogStream> Recordings { get; init; }
    }

    internal sealed class Menu
    {
        /// <summary>True when the Dustups Ranch Streams page has a completed check.</summary>
        public bool ScanFinished { get; init; }

        public IReadOnlyList<MenuChannel> Channels { get; init; } = Array.Empty<MenuChannel>();
    }

    internal static string WatchUrl(string videoId) => "https://www.youtube.com/watch?v=" + videoId;

    internal static string StreamsPageUrl(string channelId) =>
        "https://www.youtube.com/channel/" + channelId + "/streams";

    /// <summary>
    /// Completed broadcasts on the Streams page. A live or upcoming badge is the current broadcast, not a recording.
    /// Completed is false when the body is not a YouTube document.
    /// </summary>
    internal static ParseResult Read(string? html)
    {
        if (html is null || !YouTubeUrlHelper.IsYouTubeDocument(html))
        {
            return new ParseResult(false, Array.Empty<Video>());
        }

        var badges = ReadBadges(html);
        var videos = new List<Video>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var start = 0;
        foreach (Match item in ContentPattern().Matches(html))
        {
            var id = item.Groups["id"].Value;
            var windowStart = start;
            start = item.Index + item.Length;
            if (!seen.Add(id)
                || !badges.TryGetValue(id, out var badge)
                || IsLiveOrUpcoming(badge.Text, badge.Style)
                || !IsDuration(badge.Text))
            {
                continue;
            }

            videos.Add(new Video(id, ReadTitle(html, windowStart, item.Index)));
            if (videos.Count == MaxPerChannel)
            {
                break;
            }
        }

        return new ParseResult(true, videos);
    }

    /// <summary>
    /// Video ids marked LIVE on the Streams page. Upcoming and premiere rows are skipped.
    /// Completed is false when the body is not a YouTube document.
    /// </summary>
    internal static ParseResult ReadLive(string? html)
    {
        if (html is null || !YouTubeUrlHelper.IsYouTubeDocument(html))
        {
            return new ParseResult(false, Array.Empty<Video>());
        }

        var badges = ReadBadges(html);
        var videos = new List<Video>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var start = 0;
        foreach (Match item in ContentPattern().Matches(html))
        {
            var id = item.Groups["id"].Value;
            var windowStart = start;
            start = item.Index + item.Length;
            if (!seen.Add(id)
                || !badges.TryGetValue(id, out var badge)
                || !IsLiveBadge(badge.Text, badge.Style))
            {
                continue;
            }

            videos.Add(new Video(id, ReadTitle(html, windowStart, item.Index)));
            if (videos.Count == MaxPerChannel)
            {
                break;
            }
        }

        return new ParseResult(true, videos);
    }

    private static Dictionary<string, (string Text, string Style)> ReadBadges(string html)
    {
        var badges = new Dictionary<string, (string Text, string Style)>(StringComparer.Ordinal);
        foreach (Match badge in BadgePattern().Matches(html))
        {
            var id = badge.Groups["id"].Value;
            var text = badge.Groups["text"].Value;
            var style = badge.Groups["style"].Value;
            if (!badges.TryGetValue(id, out var existing) || (IsLiveOrUpcoming(text, style) && !IsLiveOrUpcoming(existing.Text, existing.Style)))
            {
                badges[id] = (text, style);
            }
        }

        return badges;
    }

    private static string ReadTitle(string html, int windowStart, int itemIndex)
    {
        var window = html.Substring(windowStart, itemIndex - windowStart);
        // The Share button's title is the last "title" before contentId. The video name is the
        // lockup metadata title earlier in the same item.
        var titleMatches = TitlePattern().Matches(window);
        var title = titleMatches.Count == 0
            ? "Pre-recorded stream"
            : UnescapeJson(titleMatches[titleMatches.Count - 1].Groups["title"].Value);
        if (string.IsNullOrWhiteSpace(title))
        {
            title = "Pre-recorded stream";
        }

        title = title.Trim();
        if (title.Length > 180)
        {
            title = title[..177] + "…";
        }

        return title;
    }

    /// <summary>
    /// Dustups Ranch only. A pinned watch URL on that channel shares its Streams page with the
    /// live entry, and the folder uses the live name when both are in the catalog.
    /// </summary>
    internal static IReadOnlyList<ChannelSlot> DistinctChannels(IEnumerable<StreamCategory> categories)
    {
        var slots = new List<ChannelSlot>();
        var indexByChannel = new Dictionary<string, int>(StringComparer.Ordinal);
        var order = 0;
        foreach (var category in categories)
        {
            if (!category.FamilyFriendly)
            {
                continue;
            }

            foreach (var stream in category.Streams)
            {
                if (!YouTubeUrlHelper.IsCatalogChannelId(stream.ChannelId) || stream.ChannelId is null)
                {
                    continue;
                }

                if (!string.Equals(stream.ChannelId, DustupsRanchChannelId, StringComparison.Ordinal))
                {
                    continue;
                }

                var categoryName = string.IsNullOrWhiteSpace(category.Name) ? category.Id : category.Name;
                var name = string.IsNullOrWhiteSpace(stream.Name) ? stream.Id : stream.Name;
                if (!indexByChannel.TryGetValue(stream.ChannelId, out var at))
                {
                    indexByChannel[stream.ChannelId] = slots.Count;
                    slots.Add(new ChannelSlot(stream.ChannelId, name, categoryName, order));
                    order++;
                    continue;
                }

                // A pinned watch URL shares this channel. Keep the channel live entry as the folder name.
                if (FixedVideoUrl(stream.Url))
                {
                    continue;
                }

                slots[at] = new ChannelSlot(stream.ChannelId, name, categoryName, slots[at].Index);
            }
        }

        return slots;
    }

    internal static ChannelSlot? ChooseNext(
        IReadOnlyList<ChannelSlot> channels,
        Func<string, RecordedBroadcastLog.Entry?> find,
        DateTimeOffset now)
    {
        ChannelSlot? best = null;
        var bestRank = int.MaxValue;
        var bestIndex = int.MaxValue;
        var bestChecked = DateTimeOffset.MaxValue;
        foreach (var channel in channels)
        {
            var saved = find(channel.ChannelId);
            int rank;
            var index = channel.Index;
            var checkedAt = DateTimeOffset.MinValue;
            if (saved is null)
            {
                rank = 0;
            }
            else
            {
                var wait = saved.Value.Succeeded ? RecheckInterval : FailureBackoff;
                if (now - saved.Value.CheckedAt < wait)
                {
                    continue;
                }

                rank = 1;
                checkedAt = saved.Value.CheckedAt;
            }

            var earlier = rank < bestRank
                || (rank == bestRank && rank == 0 && index < bestIndex)
                || (rank == bestRank && rank == 1 && checkedAt < bestChecked);
            if (!earlier)
            {
                continue;
            }

            best = channel;
            bestRank = rank;
            bestIndex = index;
            bestChecked = checkedAt;
        }

        return best;
    }

    internal static Menu ToMenu(
        IReadOnlyList<ChannelSlot> channels,
        Func<string, RecordedBroadcastLog.Entry?> find)
    {
        var listings = new List<MenuChannel>();
        var finished = channels.Count > 0;
        foreach (var channel in channels)
        {
            var saved = find(channel.ChannelId);
            if (saved is not { Succeeded: true })
            {
                finished = false;
            }

            if (saved is not { } entry || entry.Videos.Count == 0)
            {
                continue;
            }

            listings.Add(new MenuChannel
            {
                CategoryName = channel.CategoryName,
                ChannelName = channel.Name,
                Recordings = entry.Videos.Select(video => ToStream(channel, video)).ToList()
            });
        }

        return new Menu
        {
            ScanFinished = finished,
            Channels = listings
        };
    }

    internal static CatalogStream ToStream(ChannelSlot channel, Video video) => new()
    {
        Id = IdPrefix + video.VideoId,
        Name = video.Title,
        Url = WatchUrl(video.VideoId),
        ChannelId = channel.ChannelId,
        Notes = "Pre-recorded livestream from " + channel.Name + "."
    };

    /// <summary>
    /// A recording link is playable only when its channel is one the Pre-recorded menu would list.
    /// </summary>
    internal static bool IsAllowed(CatalogStream? stream, IEnumerable<StreamCategory> categories)
    {
        if (stream is null
            || string.IsNullOrWhiteSpace(stream.Id)
            || !stream.Id.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var videoId = stream.Id[IdPrefix.Length..];
        if (!string.Equals(stream.Url, WatchUrl(videoId), StringComparison.Ordinal)
            || !YouTubeUrlHelper.IsCatalogChannelId(stream.ChannelId))
        {
            return false;
        }

        if (!Uri.TryCreate(stream.Url, UriKind.Absolute, out var uri)
            || !YouTubeUrlHelper.TryExtractVideoId(uri, out var extracted)
            || !string.Equals(extracted, videoId, StringComparison.Ordinal))
        {
            return false;
        }

        return DistinctChannels(categories).Any(slot =>
            string.Equals(slot.ChannelId, stream.ChannelId, StringComparison.Ordinal));
    }

    private static bool FixedVideoUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && YouTubeUrlHelper.TryExtractVideoId(uri, out _);

    private static bool IsLiveOrUpcoming(string text, string style) =>
        IsLiveBadge(text, style)
        || text.Equals("Upcoming", StringComparison.OrdinalIgnoreCase)
        || text.Equals("Premiere", StringComparison.OrdinalIgnoreCase);

    private static bool IsLiveBadge(string text, string style) =>
        style.Contains("LIVE", StringComparison.OrdinalIgnoreCase)
        || text.Equals("LIVE", StringComparison.OrdinalIgnoreCase);

    private static bool IsDuration(string text) => DurationPattern().IsMatch(text);

    private static string UnescapeJson(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                builder.Append(value[i]);
                continue;
            }

            var next = value[++i];
            switch (next)
            {
                case '"':
                case '\\':
                case '/':
                    builder.Append(next);
                    break;
                case 'n':
                    builder.Append('\n');
                    break;
                case 'r':
                    builder.Append('\r');
                    break;
                case 't':
                    builder.Append('\t');
                    break;
                case 'u' when i + 4 < value.Length
                    && ushort.TryParse(value.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code):
                    builder.Append((char)code);
                    i += 4;
                    break;
                default:
                    builder.Append(next);
                    break;
            }
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"""text"":""(?<text>[^""]{1,40})"",""badgeStyle"":""(?<style>[^""]+)"",""animationActivationTargetId"":""(?<id>[\w-]{11})""", RegexOptions.CultureInvariant)]
    private static partial Regex BadgePattern();

    [GeneratedRegex(@"""contentId"":""(?<id>[\w-]{11})"",""contentType"":""LOCKUP_CONTENT_TYPE_VIDEO""", RegexOptions.CultureInvariant)]
    private static partial Regex ContentPattern();

    [GeneratedRegex(@"""lockupMetadataViewModel"":\{""title"":\{""content"":""(?<title>(?:\\.|[^""\\])*)""", RegexOptions.CultureInvariant)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"^\d+:\d{2}(?::\d{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex DurationPattern();
}
