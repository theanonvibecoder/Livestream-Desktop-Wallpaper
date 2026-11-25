using System.IO;
using System.Text.Json;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Recent completed livestreams for each catalog channel. Kept under %AppData% with the availability log,
/// so a normal uninstall leaves the links in place.
/// </summary>
internal sealed class RecordedBroadcastLog
{
    internal const string FileName = "prerecorded.json";

    internal readonly record struct Entry(
        string ChannelId,
        bool Succeeded,
        DateTimeOffset CheckedAt,
        IReadOnlyList<RecordedBroadcasts.Video> Videos);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly string _path;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _channels = new(StringComparer.Ordinal);

    internal RecordedBroadcastLog(string path)
    {
        _path = path;
    }

    internal static RecordedBroadcastLog CreateDefault()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ActiveWallpaperAppForLivestreams");
        return new RecordedBroadcastLog(Path.Combine(folder, FileName));
    }

    internal string FilePath => _path;

    internal Entry? Find(string? channelId)
    {
        if (!YouTubeUrlHelper.IsCatalogChannelId(channelId) || channelId is null)
        {
            return null;
        }

        lock (_gate)
        {
            return _channels.TryGetValue(channelId, out var entry) ? entry : null;
        }
    }

    /// <summary>
    /// Title of a saved recording for this watch URL.
    /// When <paramref name="eligibleChannelIds"/> is set, links from any other channel are ignored.
    /// </summary>
    internal string? FindTitle(string? url, IReadOnlyCollection<string>? eligibleChannelIds = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !YouTubeUrlHelper.TryExtractVideoId(uri, out var videoId))
        {
            return null;
        }

        lock (_gate)
        {
            foreach (var entry in _channels.Values)
            {
                if (eligibleChannelIds is not null && !eligibleChannelIds.Contains(entry.ChannelId))
                {
                    continue;
                }

                foreach (var video in entry.Videos)
                {
                    if (string.Equals(video.VideoId, videoId, StringComparison.Ordinal))
                    {
                        return video.Title;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// A failed check keeps the previous links. The next try waits <see cref="RecordedBroadcasts.FailureBackoff"/>.
    /// </summary>
    internal void RecordFailure(string channelId, DateTimeOffset checkedAt)
    {
        if (!YouTubeUrlHelper.IsCatalogChannelId(channelId))
        {
            return;
        }

        lock (_gate)
        {
            var videos = _channels.TryGetValue(channelId, out var previous)
                ? previous.Videos
                : Array.Empty<RecordedBroadcasts.Video>();
            _channels[channelId] = new Entry(channelId, Succeeded: false, Clamp(checkedAt), videos);
            SaveLocked();
        }
    }

    /// <summary>
    /// Saves the check. Returns true when the links shown in the tray changed.
    /// A repeated list still updates the check time so the channel is not fetched again immediately.
    /// </summary>
    internal bool Record(string channelId, IReadOnlyList<RecordedBroadcasts.Video> videos, DateTimeOffset checkedAt)
    {
        if (!YouTubeUrlHelper.IsCatalogChannelId(channelId))
        {
            return false;
        }

        var kept = new List<RecordedBroadcasts.Video>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var video in videos)
        {
            if (string.IsNullOrWhiteSpace(video.VideoId)
                || video.VideoId.Length != 11
                || !seen.Add(video.VideoId))
            {
                continue;
            }

            var title = string.IsNullOrWhiteSpace(video.Title) ? "Pre-recorded stream" : video.Title.Trim();
            kept.Add(new RecordedBroadcasts.Video(video.VideoId, title));
            if (kept.Count == RecordedBroadcasts.MaxPerChannel)
            {
                break;
            }
        }

        lock (_gate)
        {
            var changed = !_channels.TryGetValue(channelId, out var previous) || !SameVideos(previous.Videos, kept);
            _channels[channelId] = new Entry(channelId, Succeeded: true, Clamp(checkedAt), kept);
            SaveLocked();
            return changed;
        }
    }

    private static bool SameVideos(
        IReadOnlyList<RecordedBroadcasts.Video> left,
        IReadOnlyList<RecordedBroadcasts.Video> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].VideoId, right[i].VideoId, StringComparison.Ordinal)
                || !string.Equals(left[i].Title, right[i].Title, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    internal void Load()
    {
        lock (_gate)
        {
            _channels.Clear();
            try
            {
                if (!File.Exists(_path))
                {
                    AppLog.Info($"No pre-recorded list at {_path}.");
                    return;
                }

                var json = File.ReadAllText(_path);
                var model = JsonSerializer.Deserialize<FileModel>(json, JsonOptions);
                if (model?.Channels is null)
                {
                    AppLog.Warn("Pre-recorded list was empty or unusable; starting a new one.");
                    PreserveUnreadable();
                    return;
                }

                foreach (var channel in model.Channels)
                {
                    if (!YouTubeUrlHelper.IsCatalogChannelId(channel.ChannelId))
                    {
                        continue;
                    }

                    var videos = new List<RecordedBroadcasts.Video>();
                    if (channel.Videos is not null)
                    {
                        foreach (var video in channel.Videos)
                        {
                            if (string.IsNullOrWhiteSpace(video.VideoId) || video.VideoId.Length != 11)
                            {
                                continue;
                            }

                            var title = string.IsNullOrWhiteSpace(video.Title) ? "Pre-recorded stream" : video.Title.Trim();
                            videos.Add(new RecordedBroadcasts.Video(video.VideoId, title));
                        }
                    }

                    _channels[channel.ChannelId] = new Entry(
                        channel.ChannelId,
                        channel.Succeeded,
                        Clamp(channel.CheckedAt),
                        videos);
                }

                var listed = _channels.Values.Sum(entry => entry.Videos.Count);
                AppLog.Info($"Pre-recorded list: {_channels.Count} channels, {listed} links ({_path}).");
            }
            catch (Exception ex)
            {
                AppLog.Error("Failed to load the pre-recorded list; starting a new one.", ex);
                _channels.Clear();
                PreserveUnreadable();
            }
        }
    }

    private static DateTimeOffset Clamp(DateTimeOffset checkedAt)
    {
        var at = checkedAt.ToUniversalTime();
        var now = DateTimeOffset.UtcNow;
        return at > now.AddMinutes(1) ? now : at;
    }

    private void SaveLocked()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var model = new FileModel
            {
                Version = 1,
                Channels = _channels.Values
                    .OrderBy(entry => entry.ChannelId, StringComparer.Ordinal)
                    .Select(entry => new ChannelModel
                    {
                        ChannelId = entry.ChannelId,
                        Succeeded = entry.Succeeded,
                        CheckedAt = entry.CheckedAt,
                        Videos = entry.Videos.Select(video => new VideoModel
                        {
                            VideoId = video.VideoId,
                            Title = video.Title
                        }).ToList()
                    })
                    .ToList()
            };
            var json = JsonSerializer.Serialize(model, JsonOptions);
            var temp = _path + ".tmp";
            var backup = _path + ".bak";
            File.WriteAllText(temp, json);
            if (File.Exists(_path))
            {
                File.Replace(temp, _path, backup, ignoreMetadataErrors: true);
                try
                {
                    File.Delete(backup);
                }
                catch
                {
                    // The new file is already in place.
                }
            }
            else
            {
                File.Move(temp, _path);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to save the pre-recorded list.", ex);
        }
    }

    private void PreserveUnreadable()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var badPath = _path + ".bad";
            if (File.Exists(badPath))
            {
                File.Delete(badPath);
            }

            File.Move(_path, badPath);
            AppLog.Warn($"Moved unreadable pre-recorded list to {badPath}.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not preserve the unreadable pre-recorded list: {ex.Message}");
        }
    }

    private sealed class FileModel
    {
        public int Version { get; set; } = 1;

        public List<ChannelModel> Channels { get; set; } = new();
    }

    private sealed class ChannelModel
    {
        public string ChannelId { get; set; } = string.Empty;

        public bool Succeeded { get; set; }

        public DateTimeOffset CheckedAt { get; set; }

        public List<VideoModel>? Videos { get; set; }
    }

    private sealed class VideoModel
    {
        public string VideoId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
    }
}
