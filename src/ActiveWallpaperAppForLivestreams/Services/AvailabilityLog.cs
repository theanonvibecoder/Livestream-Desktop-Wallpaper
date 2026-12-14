using System.IO;
using System.Text.Json;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Last completed live check for each catalog stream. Kept under %AppData% so a normal uninstall
/// leaves it in place and the next install does not ask YouTube again before the schedule says to.
/// </summary>
internal sealed class AvailabilityLog
{
    internal const string FileName = "availability-log.json";

    internal readonly record struct Check(string StreamId, string? ChannelId, bool Available, DateTimeOffset CheckedAt);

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
    private readonly Dictionary<string, Check> _checks = new(StringComparer.OrdinalIgnoreCase);
    private bool _unwritten;

    internal AvailabilityLog(string path)
    {
        _path = path;
    }

    internal static AvailabilityLog CreateDefault()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ActiveWallpaperAppForLivestreams");
        return new AvailabilityLog(Path.Combine(folder, FileName));
    }

    internal string FilePath => _path;

    internal Check? Find(string? streamId)
    {
        if (string.IsNullOrWhiteSpace(streamId))
        {
            return null;
        }

        lock (_gate)
        {
            return _checks.TryGetValue(streamId, out var check) ? check : null;
        }
    }

    /// <summary>True when the stored available flag changed, including the first time a stream is stored.</summary>
    internal bool Record(string streamId, string? channelId, bool available, DateTimeOffset checkedAt)
    {
        if (string.IsNullOrWhiteSpace(streamId))
        {
            return false;
        }

        var at = checkedAt.ToUniversalTime();
        var now = DateTimeOffset.UtcNow;
        if (at > now.AddMinutes(1))
        {
            at = now;
        }

        lock (_gate)
        {
            var channel = string.IsNullOrWhiteSpace(channelId) ? null : channelId.Trim();
            var hasPrevious = _checks.TryGetValue(streamId, out var previous);
            var changed = !hasPrevious || previous.Available != available;
            var channelChanged = hasPrevious
                && !string.Equals(previous.ChannelId, channel, StringComparison.Ordinal);
            _checks[streamId] = new Check(streamId, channel, available, at);
            // A repeated live flag only refreshes CheckedAt in memory. The file is rewritten
            // when the live flag changes, when the channel changes, or when Flush writes the
            // pending check times so the schedule stays correct after a restart.
            if (changed || channelChanged)
            {
                SaveLocked();
                _unwritten = false;
            }
            else
            {
                _unwritten = true;
            }

            return changed;
        }
    }

    /// <summary>Writes check times that were kept in memory while the live flag stayed the same.</summary>
    internal void Flush()
    {
        lock (_gate)
        {
            if (!_unwritten)
            {
                return;
            }

            SaveLocked();
            _unwritten = false;
        }
    }

    internal void Load()
    {
        lock (_gate)
        {
            _checks.Clear();
            try
            {
                if (!File.Exists(_path))
                {
                    AppLog.Info($"No availability log at {_path}.");
                    return;
                }

                var json = File.ReadAllText(_path);
                var model = JsonSerializer.Deserialize<FileModel>(json, JsonOptions);
                if (model?.Checks is null)
                {
                    AppLog.Warn("Availability log was empty or unusable; starting a new one.");
                    PreserveUnreadable();
                    return;
                }

                var now = DateTimeOffset.UtcNow.AddMinutes(1);
                foreach (var check in model.Checks)
                {
                    if (string.IsNullOrWhiteSpace(check.StreamId))
                    {
                        continue;
                    }

                    var at = check.CheckedAt.ToUniversalTime();
                    if (at > now)
                    {
                        at = DateTimeOffset.UtcNow;
                    }

                    _checks[check.StreamId] = new Check(
                        check.StreamId,
                        string.IsNullOrWhiteSpace(check.ChannelId) ? null : check.ChannelId.Trim(),
                        check.Available,
                        at);
                }

                var recent = _checks.Values.Count(check => check.Available);
                AppLog.Info($"Availability log: {_checks.Count} checks, {recent} recently available ({_path}).");
            }
            catch (Exception ex)
            {
                AppLog.Error("Failed to load the availability log; starting a new one.", ex);
                _checks.Clear();
                PreserveUnreadable();
            }
        }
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
                Checks = _checks.Values
                    .OrderBy(check => check.StreamId, StringComparer.OrdinalIgnoreCase)
                    .Select(check => new CheckModel
                    {
                        StreamId = check.StreamId,
                        ChannelId = check.ChannelId,
                        Available = check.Available,
                        CheckedAt = check.CheckedAt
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
            AppLog.Error("Failed to save the availability log.", ex);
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
            AppLog.Warn($"Moved unreadable availability log to {badPath}.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not preserve the unreadable availability log: {ex.Message}");
        }
    }

    private sealed class FileModel
    {
        public int Version { get; set; } = 1;

        public List<CheckModel> Checks { get; set; } = new();
    }

    private sealed class CheckModel
    {
        public string StreamId { get; set; } = string.Empty;

        public string? ChannelId { get; set; }

        public bool Available { get; set; }

        public DateTimeOffset CheckedAt { get; set; }
    }
}
