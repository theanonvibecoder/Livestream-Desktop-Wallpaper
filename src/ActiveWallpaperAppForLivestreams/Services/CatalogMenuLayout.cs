using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Tray and picker share one arrangement: a Live now folder, then each category with live streams first.
/// A dot marks a stream whose availability check succeeded.
/// </summary>
internal static class CatalogMenuLayout
{
    internal const string PinnedFolderName = "Pinned";
    internal const string PinMark = "★ ";
    internal const int MaxPinnedStreams = 8;
    internal const string LiveNowFolderName = "Live now";
    internal const string LiveMark = "● ";
    internal const string CheckingMessage = "Checking which streams are live…";
    internal const string NoneLiveMessage = "None are live right now";
    internal const string CheckFailedMessage = "Could not check which streams are live";
    internal const string PreRecordedFolderName = "Pre-recorded";
    internal const string PreRecordedLookingMessage = "Looking for pre-recorded streams…";
    internal const string PreRecordedNoneMessage = "No pre-recorded streams found yet";
    internal const string NoLiveStreamLabel = "None (No Live Stream)";
    internal const string NoLiveStreamToolTip =
        "Clear the wallpaper livestream. The app stays in the tray until you pick a stream.";
    internal const string NoLiveStreamStatus = "No livestream";

    /// <summary>Picker tag for the blank-desktop choice. It is not a catalog stream.</summary>
    internal static readonly object NoLiveStreamTag = new();

    internal readonly record struct Folder(string Name, IReadOnlyList<Row> Rows)
    {
        public IReadOnlyList<Folder> Children { get; init; } = Array.Empty<Folder>();
    }

    internal readonly record struct Row(string Label, CatalogStream? Stream, string ToolTip)
    {
        public bool ClearsLiveStream { get; init; }

        public bool IsCurrent { get; init; }

        public bool CanPin { get; init; }

        public bool Pinned { get; init; }
    }

    internal static Row NoLiveStreamRow(bool selected) => new(
        selected ? NoLiveStreamLabel + "  (current)" : NoLiveStreamLabel,
        null,
        NoLiveStreamToolTip)
    {
        ClearsLiveStream = true,
        IsCurrent = selected
    };

    internal static IReadOnlyList<Folder> Build(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability,
        bool sweepInProgress = false,
        RecordedBroadcasts.Menu? recorded = null,
        string? selectedRecordingUrl = null,
        IReadOnlyList<string>? pinnedStreamIds = null)
    {
        var family = categories.Where(category => category.FamilyFriendly).ToList();
        var pins = NormalizePins(pinnedStreamIds, family);
        var pinned = new HashSet<string>(pins, StringComparer.OrdinalIgnoreCase);
        var liveRows = new List<Row>();
        if (availability is not null)
        {
            foreach (var category in family)
            {
                foreach (var stream in category.Streams)
                {
                    if (availability.TryGetValue(stream.Id, out var live) && live)
                    {
                        liveRows.Add(RowFor(stream, selectedStreamId, availability, pinned.Contains(stream.Id)));
                    }
                }
            }
        }

        IReadOnlyList<Row> liveFolderRows = liveRows.Count > 0
            ? liveRows
            : new List<Row> { new(Placeholder(availability, sweepInProgress), null, Placeholder(availability, sweepInProgress)) };

        var folders = new List<Folder>();
        if (pins.Count > 0)
        {
            var pinRows = new List<Row>();
            foreach (var id in pins)
            {
                var stream = FindFamilyStream(family, id);
                if (stream is not null)
                {
                    pinRows.Add(RowFor(stream, selectedStreamId, availability, pinned: true));
                }
            }

            if (pinRows.Count > 0)
            {
                folders.Add(new Folder(PinnedFolderName, pinRows));
            }
        }

        folders.Add(new Folder(LiveNowFolderName, liveFolderRows));

        foreach (var category in family)
        {
            var rows = OrderStreams(category.Streams, availability)
                .Select(stream => RowFor(stream, selectedStreamId, availability, pinned.Contains(stream.Id)))
                .ToList();
            if (rows.Count > 0)
            {
                folders.Add(new Folder(category.Name, rows));
            }
        }

        if (recorded is not null)
        {
            folders.Add(PreRecordedFolder(recorded, selectedRecordingUrl));
        }

        return folders;
    }

    /// <summary>
    /// Keep catalog ids that still exist, drop duplicates and pre-recorded ids, and stop at
    /// <see cref="MaxPinnedStreams"/>. Order is the order the user pinned them, newest first.
    /// </summary>
    internal static IReadOnlyList<string> NormalizePins(
        IEnumerable<string>? pins,
        IEnumerable<StreamCategory> categories)
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in categories)
        {
            if (!category.FamilyFriendly)
            {
                continue;
            }

            foreach (var stream in category.Streams)
            {
                if (string.IsNullOrWhiteSpace(stream.Id)
                    || stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!known.ContainsKey(stream.Id))
                {
                    known.Add(stream.Id, stream.Id);
                }
            }
        }

        var result = new List<string>();
        if (pins is null)
        {
            return result;
        }

        foreach (var pin in pins)
        {
            if (string.IsNullOrWhiteSpace(pin) || !known.TryGetValue(pin.Trim(), out var id))
            {
                continue;
            }

            if (result.Any(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            result.Add(id);
            if (result.Count == MaxPinnedStreams)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>Pin moves to the front. Unpin removes it. Unknown and pre-recorded ids are ignored.</summary>
    internal static IReadOnlyList<string> TogglePin(
        IEnumerable<string>? pins,
        string? streamId,
        IEnumerable<StreamCategory> categories)
    {
        var current = NormalizePins(pins, categories).ToList();
        if (string.IsNullOrWhiteSpace(streamId)
            || streamId.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
        {
            return current;
        }

        var index = current.FindIndex(id => string.Equals(id, streamId, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            current.RemoveAt(index);
            return current;
        }

        current.Insert(0, streamId.Trim());
        return NormalizePins(current, categories);
    }

    internal static bool IsPinned(IEnumerable<string>? pins, string? streamId) =>
        pins is not null
        && !string.IsNullOrWhiteSpace(streamId)
        && pins.Any(id => string.Equals(id, streamId, StringComparison.OrdinalIgnoreCase));

    private static CatalogStream? FindFamilyStream(IEnumerable<StreamCategory> family, string id)
    {
        foreach (var category in family)
        {
            foreach (var stream in category.Streams)
            {
                if (string.Equals(stream.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return stream;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The first Family Friendly catalog stream that a check marked live, in catalog order.
    /// Pre-recorded links are not catalog streams and are skipped if one is passed in.
    /// </summary>
    internal static CatalogStream? FirstAvailableLiveStream(
        IEnumerable<StreamCategory> categories,
        IReadOnlyDictionary<string, bool>? availability)
    {
        if (availability is null)
        {
            return null;
        }

        foreach (var category in categories)
        {
            if (!category.FamilyFriendly)
            {
                continue;
            }

            foreach (var stream in category.Streams)
            {
                if (string.IsNullOrWhiteSpace(stream.Id)
                    || stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                if (availability.TryGetValue(stream.Id, out var live) && live)
                {
                    return stream;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// True when a Family Friendly catalog stream other than the selected one is already marked live.
    /// </summary>
    internal static bool HasOtherLiveStream(
        IEnumerable<StreamCategory> categories,
        IReadOnlyDictionary<string, bool>? availability,
        string? selectedStreamId)
    {
        if (availability is null)
        {
            return false;
        }

        foreach (var category in categories)
        {
            if (!category.FamilyFriendly)
            {
                continue;
            }

            foreach (var stream in category.Streams)
            {
                if (string.IsNullOrWhiteSpace(stream.Id)
                    || stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
                    || string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (availability.TryGetValue(stream.Id, out var live) && live)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A different live stream is already known, so the command can switch now.</summary>
    internal static bool ShouldOfferFirstAvailableSwitch(CatalogStream? first, string? selectedStreamId) =>
        first is not null
        && !string.Equals(first.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The tray item stays enabled until the first known live stream is the one already playing.
    /// A missing live mark leaves it enabled.
    /// </summary>
    internal static bool ShouldEnableFirstAvailableSwitch(CatalogStream? first, string? selectedStreamId) =>
        first is null || ShouldOfferFirstAvailableSwitch(first, selectedStreamId);

    /// <summary>
    /// True while a sweep is in progress, or before this session has a saved check and has not finished a sweep.
    /// A saved check that already names live or offline streams is a result the menu can show.
    /// </summary>
    internal static bool ChecksStillRunning(bool sweepRunning, bool sweepCompleted, bool availabilityKnown) =>
        sweepRunning || (!sweepCompleted && !availabilityKnown);

    internal enum FirstAvailableChoice
    {
        SwitchNow,
        WaitForCheck,
        AlreadyPlaying,
        NoneLive,
        CheckDidNotFinish,
    }

    internal const string FirstAvailableWaitingMessage =
        "Checking which streams are live. This will switch to the first one found.";

    internal const string FirstAvailableNoneMessage = "None are live right now.";

    internal const string FirstAvailableCheckFailedMessage = "Could not check which streams are live.";

    internal const string FirstAvailablePendingToolTip =
        "No livestream is marked live yet. Choosing this waits for the check, then switches to the first one found.";

    internal const string FirstAvailableNoneToolTip =
        "No livestream is live right now. Choosing this tells you that.";

    internal const string FirstAvailableCheckFailedToolTip =
        "The livestream check could not tell which streams are live. Choosing this tells you that.";

    internal const string FirstAvailableAlreadyToolTip =
        "Already playing the first available livestream.";

    internal static FirstAvailableChoice ChooseFirstAvailableAction(
        CatalogStream? first,
        string? selectedStreamId,
        bool checksStillRunning,
        bool lastCheckFailed,
        bool checkHadNoAnswers = false)
    {
        if (first is not null)
        {
            return ShouldOfferFirstAvailableSwitch(first, selectedStreamId)
                ? FirstAvailableChoice.SwitchNow
                : FirstAvailableChoice.AlreadyPlaying;
        }

        if (checksStillRunning)
        {
            return FirstAvailableChoice.WaitForCheck;
        }

        return lastCheckFailed || checkHadNoAnswers
            ? FirstAvailableChoice.CheckDidNotFinish
            : FirstAvailableChoice.NoneLive;
    }

    /// <summary>
    /// A startup auto-switch armed before any catalog sweep must stay armed while the only new
    /// answers are a partial picture. The lookup for the stream already on screen can fill that
    /// picture before the sweep starts. A different live stream still switches immediately.
    /// </summary>
    internal static bool ShouldHoldAutoSwitch(bool sweepCompleted, FirstAvailableChoice choice) =>
        !sweepCompleted
        && choice != FirstAvailableChoice.SwitchNow
        && choice != FirstAvailableChoice.WaitForCheck;

    /// <summary>
    /// The startup wait is still open, so a partial picture is not the catalog result yet.
    /// The command and the Live now placeholder stay on "checking" until the sweep finishes.
    /// </summary>
    internal static bool StartupWaitKeepsCheckOpen(bool startupWaitOpen, bool sweepCompleted) =>
        startupWaitOpen && !sweepCompleted;

    internal static string FirstAvailableResultMessage(FirstAvailableChoice choice, CatalogStream? first) =>
        choice switch
        {
            FirstAvailableChoice.WaitForCheck => FirstAvailableWaitingMessage,
            FirstAvailableChoice.NoneLive => FirstAvailableNoneMessage,
            FirstAvailableChoice.CheckDidNotFinish => FirstAvailableCheckFailedMessage,
            FirstAvailableChoice.AlreadyPlaying => first is null
                ? FirstAvailableAlreadyToolTip
                : $"Already playing {first.Name}.",
            _ => string.Empty,
        };

    internal static string FirstAvailableToolTip(
        CatalogStream? first,
        string? selectedStreamId,
        bool checksStillRunning,
        bool lastCheckFailed,
        bool checkHadNoAnswers = false)
    {
        if (first is not null)
        {
            return ShouldOfferFirstAvailableSwitch(first, selectedStreamId)
                ? $"Play {first.Name}. Pre-recorded streams are skipped."
                : FirstAvailableAlreadyToolTip;
        }

        if (checksStillRunning)
        {
            return FirstAvailablePendingToolTip;
        }

        return lastCheckFailed || checkHadNoAnswers
            ? FirstAvailableCheckFailedToolTip
            : FirstAvailableNoneToolTip;
    }

    private static Folder PreRecordedFolder(RecordedBroadcasts.Menu recorded, string? selectedRecordingUrl)
    {
        var categories = new List<Folder>();
        foreach (var group in recorded.Channels.GroupBy(channel => channel.CategoryName))
        {
            var channels = group
                .Select(channel => new Folder(channel.ChannelName, RecordingRows(channel, selectedRecordingUrl)))
                .ToList();
            if (channels.Count > 0)
            {
                categories.Add(new Folder(group.Key, Array.Empty<Row>()) { Children = channels });
            }
        }

        if (categories.Count > 0)
        {
            return new Folder(PreRecordedFolderName, Array.Empty<Row>()) { Children = categories };
        }

        var message = recorded.ScanFinished ? PreRecordedNoneMessage : PreRecordedLookingMessage;
        return new Folder(PreRecordedFolderName, new[] { new Row(message, null, message) });
    }

    private static IReadOnlyList<Row> RecordingRows(RecordedBroadcasts.MenuChannel channel, string? selectedRecordingUrl)
    {
        var rows = new List<Row>(channel.Recordings.Count);
        foreach (var stream in channel.Recordings)
        {
            var notes = string.IsNullOrWhiteSpace(stream.Notes) ? stream.Url : stream.Notes + "\n" + stream.Url;
            rows.Add(new Row(LabelFor(stream, selectedStreamId: null, live: false, selectedRecordingUrl), stream, notes));
        }

        return rows;
    }

    internal static string Placeholder(IReadOnlyDictionary<string, bool>? availability, bool sweepInProgress = false)
    {
        if (availability is null
            || (sweepInProgress && !availability.Any(pair => pair.Value)))
        {
            return CheckingMessage;
        }

        return availability.Count == 0 ? CheckFailedMessage : NoneLiveMessage;
    }

    internal static IReadOnlyList<CatalogStream> OrderStreams(
        IEnumerable<CatalogStream> streams,
        IReadOnlyDictionary<string, bool>? availability)
    {
        return streams
            .Select((stream, index) => (stream, index))
            .OrderByDescending(row =>
                availability is not null
                && availability.TryGetValue(row.stream.Id, out var live)
                && live)
            .ThenBy(row => row.index)
            .Select(row => row.stream)
            .ToList();
    }

    internal static string LabelFor(
        CatalogStream stream,
        string? selectedStreamId,
        bool live,
        string? selectedRecordingUrl = null,
        bool pinned = false)
    {
        var label = (pinned ? PinMark : string.Empty) + (live ? LiveMark + stream.Name : stream.Name);
        var current = string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase)
            || (selectedRecordingUrl is not null
                && stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
                && string.Equals(stream.Url, selectedRecordingUrl, StringComparison.Ordinal));
        if (current)
        {
            label += "  (current)";
        }

        return label;
    }

    /// <summary>Notes plus a daytime line when the catalog names one time zone.</summary>
    internal static string ToolTipBody(CatalogStream stream, DateTimeOffset? now = null, TimeZoneInfo? userZone = null)
    {
        var notes = string.IsNullOrWhiteSpace(stream.Notes) ? stream.Url : stream.Notes!;
        var daylight = StreamDaylight.TryDescribe(stream.TimeZone, now ?? DateTimeOffset.Now, userZone);
        return daylight is null ? notes : notes + "\n" + daylight;
    }

    /// <summary>Browse-catalog text: notes, the address, and daytime when the zone is known.</summary>
    internal static string BrowseNotes(CatalogStream stream, DateTimeOffset? now = null, TimeZoneInfo? userZone = null)
    {
        var body = string.IsNullOrWhiteSpace(stream.Notes) ? stream.Url : stream.Notes + "\n" + stream.Url;
        var daylight = StreamDaylight.TryDescribe(stream.TimeZone, now ?? DateTimeOffset.Now, userZone);
        return daylight is null ? body : body + "\n" + daylight;
    }

    private static Row RowFor(
        CatalogStream stream,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability,
        bool pinned)
    {
        var live = false;
        var status = string.Empty;
        if (availability is not null && availability.TryGetValue(stream.Id, out var on))
        {
            live = on;
            status = on ? " Live now." : " Not live right now.";
        }

        var recorded = stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal);
        var notes = ToolTipBody(stream);
        var pinNote = recorded
            ? string.Empty
            : pinned ? " Right-click to unpin." : " Right-click to pin.";
        return new Row(LabelFor(stream, selectedStreamId, live, pinned: pinned), stream, notes + status + pinNote)
        {
            CanPin = !recorded,
            Pinned = pinned && !recorded
        };
    }
}
