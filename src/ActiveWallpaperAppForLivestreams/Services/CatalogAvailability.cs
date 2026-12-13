using System.Collections.Concurrent;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Asks YouTube which catalog streams are broadcasting now. Failed checks are left out of the map
/// so a blip is not shown as "offline".
/// </summary>
internal static class CatalogAvailability
{
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);

    internal static readonly TimeSpan PausedCheckRetry = TimeSpan.FromSeconds(2);

    /// <summary>Catalog availability checks wait while the session is locked or a fullscreen app is in front.</summary>
    internal static bool ShouldPauseCatalogChecks(bool sessionLocked, bool fullscreenInFront) =>
        sessionLocked || fullscreenInFront;

    /// <summary>
    /// One document at a time. A burst of channel pages is what YouTube answers with a shell
    /// that still looks like a YouTube document and then gets recorded as "not live".
    /// </summary>
    internal const int ProbeParallelism = 1;

    internal static readonly TimeSpan ProbeGap = TimeSpan.FromSeconds(2);

    /// <summary>Let the selected stream's own lookup finish before the catalog sweep starts.</summary>
    internal static readonly TimeSpan InitialProbeDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Plain-language schedule for the checks window. The numbers come from the probe settings above.
    /// </summary>
    internal static string FormatCheckFrequency()
    {
        var pace = ProbeParallelism == 1
            ? $"One stream at a time, {FormatDuration(ProbeGap)} apart."
            : $"{ProbeParallelism} streams at a time, {FormatDuration(ProbeGap)} apart.";
        return string.Join(
            Environment.NewLine,
            pace,
            $"Each stream is checked again after {FormatDuration(RefreshInterval)}.",
            $"The next sweep starts {FormatDuration(RefreshInterval)} after the last one.",
            $"The first sweep waits {FormatDuration(InitialProbeDelay)} after startup when a stream is due.",
            "When every saved check is still fresh, it waits until the soonest one expires.",
            "Opening this window does not change this schedule.");
    }

    internal static string FormatDuration(TimeSpan span)
    {
        if (span.TotalHours >= 1
            && span.Minutes == 0
            && span.Seconds == 0
            && span.Milliseconds == 0)
        {
            var hours = (int)span.TotalHours;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        if (span.TotalMinutes >= 1 && span.Seconds == 0 && span.Milliseconds == 0)
        {
            var minutes = (int)span.TotalMinutes;
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }

        var seconds = (int)Math.Round(span.TotalSeconds);
        return seconds == 1 ? "1 second" : $"{seconds} seconds";
    }

    /// <summary>
    /// A saved mark stays in the menu until that stream's next check is due.
    /// A click while something is already playing asks again before the picture changes.
    /// </summary>
    internal static readonly TimeSpan DisplayFreshness = RefreshInterval;

    /// <summary>
    /// A finished check that is not live should leave Live now. An unfinished check keeps the previous mark.
    /// </summary>
    internal static bool ShouldDropLiveNowMark(bool? available) => available == false;

    /// <summary>
    /// Streams whose last completed check is still inside <see cref="RefreshInterval"/> are not due.
    /// A selected or queued livestream that is due is first, in the order given. Tracked Dustups Ranch
    /// recordings that are due follow, in the saved order. Other due livestreams that were live on the
    /// last saved check come next, then the remaining due livestreams. Those last two groups are shuffled.
    /// The caller still waits <see cref="ProbeGap"/> between checks.
    /// </summary>
    internal static IReadOnlyList<CatalogStream> OrderDueStreams(
        IEnumerable<CatalogStream> streams,
        Func<string, AvailabilityLog.Check?> find,
        DateTimeOffset now,
        Random? random = null,
        IReadOnlyList<string>? priorityLiveIds = null,
        IEnumerable<CatalogStream>? recordedFirst = null)
    {
        var byId = new Dictionary<string, CatalogStream>(StringComparer.OrdinalIgnoreCase);
        foreach (var stream in streams)
        {
            if (!string.IsNullOrWhiteSpace(stream.Id))
            {
                byId[stream.Id] = stream;
            }
        }

        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var priority = new List<CatalogStream>();
        var recorded = new List<CatalogStream>();
        var previouslyLive = new List<CatalogStream>();
        var rest = new List<CatalogStream>();

        if (priorityLiveIds is not null)
        {
            foreach (var id in priorityLiveIds)
            {
                if (string.IsNullOrWhiteSpace(id)
                    || id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
                    || !byId.TryGetValue(id, out var stream)
                    || !placed.Add(stream.Id)
                    || !IsDue(stream, find, now))
                {
                    continue;
                }

                priority.Add(stream);
            }
        }

        if (recordedFirst is not null)
        {
            foreach (var stream in recordedFirst)
            {
                if (!IsTrackedDustupsRecording(stream)
                    || !placed.Add(stream.Id)
                    || !IsDue(stream, find, now))
                {
                    continue;
                }

                recorded.Add(stream);
            }
        }

        foreach (var stream in streams)
        {
            if (string.IsNullOrWhiteSpace(stream.Id) || !placed.Add(stream.Id) || !IsDue(stream, find, now))
            {
                continue;
            }

            if (IsTrackedDustupsRecording(stream))
            {
                recorded.Add(stream);
                continue;
            }

            var check = find(stream.Id);
            if (check is { Available: true })
            {
                previouslyLive.Add(stream);
            }
            else
            {
                rest.Add(stream);
            }
        }

        random ??= Random.Shared;
        Shuffle(previouslyLive, random);
        Shuffle(rest, random);
        priority.AddRange(recorded);
        priority.AddRange(previouslyLive);
        priority.AddRange(rest);
        return priority;
    }

    /// <summary>
    /// The due livestreams that should be probed before the Dustups Ranch pre-recorded list,
    /// and the livestreams that follow that list. Priority ids stay in the order given.
    /// </summary>
    internal readonly record struct ProbeGroups(
        IReadOnlyList<CatalogStream> Priority,
        IReadOnlyList<CatalogStream> Others);

    internal static ProbeGroups SplitPriority(
        IReadOnlyList<CatalogStream> orderedDue,
        IReadOnlyList<string>? priorityIds)
    {
        var priority = new List<CatalogStream>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (priorityIds is not null)
        {
            foreach (var id in priorityIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                CatalogStream? match = null;
                foreach (var stream in orderedDue)
                {
                    if (string.Equals(stream.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        match = stream;
                        break;
                    }
                }

                if (match is null || !taken.Add(match.Id))
                {
                    continue;
                }

                priority.Add(match);
            }
        }

        var others = new List<CatalogStream>();
        foreach (var stream in orderedDue)
        {
            if (string.IsNullOrWhiteSpace(stream.Id) || !taken.Add(stream.Id))
            {
                continue;
            }

            others.Add(stream);
        }

        return new ProbeGroups(priority, others);
    }

    /// <summary>A saved Dustups Ranch episode. Other channels are not pulled ahead of livestreams.</summary>
    internal static bool IsTrackedDustupsRecording(CatalogStream stream) =>
        !string.IsNullOrWhiteSpace(stream.Id)
        && stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
        && string.Equals(stream.ChannelId, RecordedBroadcasts.DustupsRanchChannelId, StringComparison.Ordinal);

    private static bool IsDue(CatalogStream stream, Func<string, AvailabilityLog.Check?> find, DateTimeOffset now)
    {
        var check = find(stream.Id);
        return check is not { } saved || now - saved.CheckedAt >= RefreshInterval;
    }

    /// <summary>
    /// Scheduled wait for a sweep. Checks run <see cref="ProbeParallelism"/> at a time, and each one
    /// waits <see cref="ProbeGap"/> before the sweep can finish. YouTube's reply time is extra.
    /// </summary>
    internal static TimeSpan ExpectedCheckDuration(int streamCount)
    {
        if (streamCount <= 0 || ProbeParallelism <= 0)
        {
            return TimeSpan.Zero;
        }

        var waves = (streamCount + ProbeParallelism - 1) / ProbeParallelism;
        return TimeSpan.FromTicks(ProbeGap.Ticks * waves);
    }

    /// <summary>Count and gap-based finish time for the checks window.</summary>
    internal static string FormatSweepSummary(int streamCount)
    {
        if (streamCount <= 0)
        {
            return "No streams to check.";
        }

        var count = streamCount == 1 ? "1 stream to check." : $"{streamCount} streams to check.";
        return $"{count} About {FormatDuration(ExpectedCheckDuration(streamCount))} until finished.";
    }

    /// <summary>One short log line. The window header still uses <see cref="FormatSweepSummary"/>.</summary>
    internal static string FormatSweepLogLine(int streamCount)
    {
        if (streamCount <= 0)
        {
            return CheckProgressLog.NoStreamsDueMessage;
        }

        var count = streamCount == 1 ? "1 stream" : $"{streamCount} streams";
        return $"{count} · about {FormatDuration(ExpectedCheckDuration(streamCount))}.";
    }

    private static void Shuffle<T>(IList<T> items, Random random)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>
    /// Before the first sweep, wait out a check that is not due yet. When something is already due,
    /// wait <see cref="InitialProbeDelay"/> so startup does not stack on the playing stream's lookup.
    /// After a sweep, the next one is a full <see cref="RefreshInterval"/> later even if a check failed.
    /// </summary>
    internal static TimeSpan DelayUntilNextProbe(
        bool startup,
        IEnumerable<CatalogStream> streams,
        Func<string, AvailabilityLog.Check?> find,
        DateTimeOffset now)
    {
        if (!startup)
        {
            return RefreshInterval;
        }

        TimeSpan? soonest = null;
        var anyDue = false;
        foreach (var stream in streams)
        {
            if (string.IsNullOrWhiteSpace(stream.Id))
            {
                continue;
            }

            var check = find(stream.Id);
            if (check is null || now - check.Value.CheckedAt >= RefreshInterval)
            {
                anyDue = true;
                continue;
            }

            var remaining = RefreshInterval - (now - check.Value.CheckedAt);
            if (soonest is null || remaining < soonest)
            {
                soonest = remaining;
            }
        }

        if (anyDue || soonest is null || soonest < InitialProbeDelay)
        {
            return InitialProbeDelay;
        }

        return soonest.Value;
    }

    /// <summary>
    /// Menu marks from the last finished check. A mark stays until the next probe finishes and replaces it.
    /// Null when nothing has been checked yet.
    /// </summary>
    internal static IReadOnlyDictionary<string, bool>? MenuAvailability(
        IEnumerable<CatalogStream> streams,
        Func<string, AvailabilityLog.Check?> find,
        DateTimeOffset now)
    {
        _ = now;
        Dictionary<string, bool>? map = null;
        foreach (var stream in streams)
        {
            if (string.IsNullOrWhiteSpace(stream.Id))
            {
                continue;
            }

            var check = find(stream.Id);
            if (check is not { } saved)
            {
                continue;
            }

            map ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            map[stream.Id] = saved.Available;
        }

        return map;
    }

    /// <summary>
    /// Live now is rebuilt after every finished probe, including when the live/offline flag did not change.
    /// The menu keeps the last finished mark until the next probe finishes. A later probe that finds the same
    /// answer has to put that stream back before the rest of the catalog is checked.
    /// </summary>
    internal static bool ShouldRefreshMenuAfterProbe(bool availableFlagChanged)
    {
        // availableFlagChanged is false when YouTube repeats the stored answer. That stream
        // can still be missing from Live now, so both answers refresh the menu.
        _ = availableFlagChanged;
        return true;
    }

    /// <summary>
    /// True when two menu maps would draw the same dots and the same Live now rows.
    /// A null map is the same as another null map. An empty map is a finished check with no answers.
    /// </summary>
    internal static bool SameMenuAvailability(
        IReadOnlyDictionary<string, bool>? left,
        IReadOnlyDictionary<string, bool>? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        foreach (var pair in left)
        {
            if (!right.TryGetValue(pair.Key, out var value) || value != pair.Value)
            {
                return false;
            }
        }

        return true;
    }

    internal static bool MenuShowsALiveStream(IReadOnlyDictionary<string, bool>? availability)
    {
        if (availability is null)
        {
            return false;
        }

        foreach (var pair in availability)
        {
            if (pair.Value)
            {
                return true;
            }
        }

        return false;
    }

    internal readonly record struct ChannelCheckUpdate(string StreamId, string Name, string? ChannelId, bool Available);

    /// <summary>
    /// Rows a finished channel lookup should write into the availability log.
    /// Nothing on air clears every catalog row for that channel, including a pinned watch URL,
    /// so Switch to first available livestream cannot open a stale sibling of the same channel.
    /// A broadcast marks channel live rows, and marks a pinned watch URL live only when that
    /// video is the broadcast. A different pinned video is left unchanged so a second camera
    /// that is still on air is not cleared. Pre-recorded ids are skipped.
    /// </summary>
    internal static IReadOnlyList<ChannelCheckUpdate> UpdatesForChannelLookup(
        IEnumerable<CatalogStream> streams,
        string? channelId,
        string? liveVideoId)
    {
        if (string.IsNullOrWhiteSpace(channelId))
        {
            return Array.Empty<ChannelCheckUpdate>();
        }

        var channel = channelId.Trim();
        var broadcastId = string.IsNullOrWhiteSpace(liveVideoId) ? null : liveVideoId.Trim();
        var updates = new List<ChannelCheckUpdate>();
        foreach (var stream in streams)
        {
            if (string.IsNullOrWhiteSpace(stream.Id)
                || stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
                || !string.Equals(stream.ChannelId, channel, StringComparison.Ordinal))
            {
                continue;
            }

            if (TryPinnedVideoId(stream, out var pinnedId))
            {
                if (broadcastId is null)
                {
                    updates.Add(new ChannelCheckUpdate(stream.Id, stream.Name, stream.ChannelId, false));
                }
                else if (string.Equals(pinnedId, broadcastId, StringComparison.Ordinal))
                {
                    updates.Add(new ChannelCheckUpdate(stream.Id, stream.Name, stream.ChannelId, true));
                }

                continue;
            }

            updates.Add(new ChannelCheckUpdate(stream.Id, stream.Name, stream.ChannelId, broadcastId is not null));
        }

        return updates;
    }

    private static bool TryPinnedVideoId(CatalogStream stream, out string videoId)
    {
        videoId = string.Empty;
        return !string.IsNullOrWhiteSpace(stream.Url)
            && Uri.TryCreate(stream.Url, UriKind.Absolute, out var uri)
            && YouTubeUrlHelper.TryExtractVideoId(uri, out videoId);
    }

    internal static async Task<IReadOnlyDictionary<string, bool>> ProbeAsync(
        IEnumerable<CatalogStream> streams,
        CancellationToken cancellationToken = default,
        Action<CatalogStream, bool>? onCompleted = null,
        Action<CatalogStream>? onUnknown = null)
    {
        var list = streams.Where(stream => !string.IsNullOrWhiteSpace(stream.Id)).ToList();
        var results = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var channelChecks = new ConcurrentDictionary<string, Task<bool?>>(StringComparer.Ordinal);
        var videoChecks = new ConcurrentDictionary<string, Task<bool?>>(StringComparer.Ordinal);
        using var gate = new SemaphoreSlim(ProbeParallelism);

        await Task.WhenAll(list.Select(stream => ProbeOneAsync(
            stream,
            results,
            channelChecks,
            videoChecks,
            gate,
            cancellationToken,
            onCompleted,
            onUnknown))).ConfigureAwait(false);

        return results;
    }

    private static async Task ProbeOneAsync(
        CatalogStream stream,
        ConcurrentDictionary<string, bool> results,
        ConcurrentDictionary<string, Task<bool?>> channelChecks,
        ConcurrentDictionary<string, Task<bool?>> videoChecks,
        SemaphoreSlim gate,
        CancellationToken cancellationToken,
        Action<CatalogStream, bool>? onCompleted,
        Action<CatalogStream>? onUnknown)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var reported = false;
        try
        {
            var available = await ProbeStreamAsync(stream, channelChecks, videoChecks, cancellationToken)
                .ConfigureAwait(false);
            if (available is bool value)
            {
                results[stream.Id] = value;
                reported = true;
                try
                {
                    onCompleted?.Invoke(stream, value);
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Could not record the availability check for {stream.Id}: {ex.Message}");
                }
            }
            else
            {
                reported = true;
                try
                {
                    onUnknown?.Invoke(stream);
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Could not record the failed availability check for {stream.Id}: {ex.Message}");
                }
            }

            await Task.Delay(ProbeGap, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException)
        {
            if (!reported)
            {
                try
                {
                    onUnknown?.Invoke(stream);
                }
                catch (Exception callbackEx)
                {
                    AppLog.Warn($"Could not record the failed availability check for {stream.Id}: {callbackEx.Message}");
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static Task<bool?> ProbeStreamAsync(
        CatalogStream stream,
        ConcurrentDictionary<string, Task<bool?>> channelChecks,
        ConcurrentDictionary<string, Task<bool?>> videoChecks,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(stream.Url)
            && Uri.TryCreate(stream.Url, UriKind.Absolute, out var uri)
            && YouTubeUrlHelper.TryExtractVideoId(uri, out var videoId))
        {
            return videoChecks.GetOrAdd(
                videoId,
                id => YouTubeUrlHelper.TryProbePlaybackAvailableAsync(
                    "https://www.youtube.com/watch?v=" + id,
                    channelId: null,
                    cancellationToken));
        }

        if (!string.IsNullOrWhiteSpace(stream.ChannelId))
        {
            return channelChecks.GetOrAdd(
                stream.ChannelId,
                id => YouTubeUrlHelper.TryProbePlaybackAvailableAsync(stream.Url, id, cancellationToken));
        }

        return YouTubeUrlHelper.TryProbePlaybackAvailableAsync(stream.Url, stream.ChannelId, cancellationToken);
    }
}
