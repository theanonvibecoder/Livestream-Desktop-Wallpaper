using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Tray and picker share one arrangement: a Live now folder, then each category with live streams first.
/// A dot marks a stream whose availability check succeeded.
/// </summary>
internal static class CatalogMenuLayout
{
    internal const string LiveNowFolderName = "Live now";
    internal const string LiveMark = "● ";
    internal const string CheckingMessage = "Checking which streams are live…";
    internal const string NoneLiveMessage = "None are live right now";
    internal const string CheckFailedMessage = "Could not check which streams are live";

    internal readonly record struct Folder(string Name, IReadOnlyList<Row> Rows);

    internal readonly record struct Row(string Label, CatalogStream? Stream, string ToolTip);

    internal static IReadOnlyList<Folder> Build(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability,
        bool sweepInProgress = false)
    {
        var family = categories.Where(category => category.FamilyFriendly).ToList();
        var liveRows = new List<Row>();
        if (availability is not null)
        {
            foreach (var category in family)
            {
                foreach (var stream in category.Streams)
                {
                    if (availability.TryGetValue(stream.Id, out var live) && live)
                    {
                        liveRows.Add(RowFor(stream, selectedStreamId, availability));
                    }
                }
            }
        }

        IReadOnlyList<Row> liveFolderRows = liveRows.Count > 0
            ? liveRows
            : new List<Row> { new(Placeholder(availability, sweepInProgress), null, Placeholder(availability, sweepInProgress)) };

        var folders = new List<Folder>
        {
            new(LiveNowFolderName, liveFolderRows)
        };

        foreach (var category in family)
        {
            var rows = OrderStreams(category.Streams, availability)
                .Select(stream => RowFor(stream, selectedStreamId, availability))
                .ToList();
            if (rows.Count > 0)
            {
                folders.Add(new Folder(category.Name, rows));
            }
        }

        return folders;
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

    internal static string LabelFor(CatalogStream stream, string? selectedStreamId, bool live)
    {
        var label = live ? LiveMark + stream.Name : stream.Name;
        if (string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase))
        {
            label += "  (current)";
        }

        return label;
    }

    private static Row RowFor(
        CatalogStream stream,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability)
    {
        var live = false;
        var status = string.Empty;
        if (availability is not null && availability.TryGetValue(stream.Id, out var on))
        {
            live = on;
            status = on ? " Live now." : " Not live right now.";
        }

        var notes = string.IsNullOrWhiteSpace(stream.Notes) ? stream.Url : stream.Notes!;
        return new Row(LabelFor(stream, selectedStreamId, live), stream, notes + status);
    }
}
