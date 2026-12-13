using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class CatalogBrowseTests
{
    private static CatalogStream Stream(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Url = "https://www.youtube.com/watch?v=" + id
    };

    private static StreamCategory Category(string name, bool familyFriendly, params CatalogStream[] streams) => new()
    {
        Name = name,
        FamilyFriendly = familyFriendly,
        Streams = streams.ToList()
    };

    private static IReadOnlyList<StreamCategory> Catalog() =>
    [
        Category(
            "Habitat",
            true,
            Stream("wolf", "Wolf Cam"),
            Stream("bear", "Bear Den"),
            Stream("eagle", "Eagle Nest")),
        Category("Other", false, Stream("hidden", "Hidden Cam"))
    ];

    [Fact]
    public void BrowseFilter_MatchesNameAndLiveNow()
    {
        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["wolf"] = true,
            ["bear"] = false,
            ["eagle"] = true
        };
        var folders = CatalogMenuLayout.Build(Catalog(), selectedStreamId: null, availability);
        var named = CatalogMenuLayout.FilterBrowseFolders(folders, "wolf", liveOnly: false, availability);
        Assert.Contains(named.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "wolf");
        Assert.DoesNotContain(named.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "bear");

        var live = CatalogMenuLayout.FilterBrowseFolders(folders, nameFilter: null, liveOnly: true, availability);
        Assert.Contains(live.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "wolf");
        Assert.Contains(live.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "eagle");
        Assert.DoesNotContain(live.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "bear");
        Assert.DoesNotContain(live.SelectMany(folder => folder.Rows), row => row.Stream?.Id == "hidden");

        var both = CatalogMenuLayout.FilterBrowseFolders(folders, "eagle", liveOnly: true, availability);
        var matches = both.SelectMany(folder => folder.Rows).Where(row => row.Stream is not null).ToList();
        Assert.NotEmpty(matches);
        Assert.All(matches, row => Assert.Equal("eagle", row.Stream!.Id));
    }

    [Fact]
    public void TypeAhead_PrefersANameThatStartsWithTheTypedText()
    {
        var categories = Catalog();
        Assert.Equal("bear", CatalogMenuLayout.TypeAheadMatch(categories, "be")?.Id);
        Assert.Equal("wolf", CatalogMenuLayout.TypeAheadMatch(categories, "cam")?.Id);
        Assert.Null(CatalogMenuLayout.TypeAheadMatch(categories, "hidden"));
        Assert.Null(CatalogMenuLayout.TypeAheadMatch(categories, " "));
    }

    [Fact]
    public void RecentStreams_KeepHistorySeparateFromPins()
    {
        var recent = CatalogMenuLayout.RememberRecent(["bear", "wolf"], "eagle");
        Assert.Equal(new[] { "eagle", "bear", "wolf" }, recent);

        recent = CatalogMenuLayout.RememberRecent(recent, "bear");
        Assert.Equal(new[] { "bear", "eagle", "wolf" }, recent);

        for (var i = 0; i < 8; i++)
        {
            recent = CatalogMenuLayout.RememberRecent(recent, "id" + i);
        }

        Assert.Equal(CatalogMenuLayout.MaxRecentStreams, recent.Count);
        Assert.Equal("id7", recent[0]);
        Assert.DoesNotContain(CatalogMenuLayout.RememberRecent(recent, RecordedBroadcasts.IdPrefix + "clip"), id => id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal));

        var folder = CatalogMenuLayout.RecentStreamsFolder(Catalog(), ["eagle", "missing", "wolf"], selectedStreamId: "wolf", availability: null);
        Assert.Equal(CatalogMenuLayout.RecentStreamsFolderName, folder.Name);
        Assert.Equal(new[] { "eagle", "wolf" }, folder.Rows.Select(row => row.Stream!.Id).ToArray());
        Assert.DoesNotContain(folder.Rows, row => row.Stream?.Id == "hidden");

        var empty = CatalogMenuLayout.RecentStreamsFolder(Catalog(), [], selectedStreamId: null, availability: null);
        Assert.Equal(CatalogMenuLayout.RecentStreamsEmptyMessage, Assert.Single(empty.Rows).Label);
        Assert.Null(Assert.Single(empty.Rows).Stream);
    }

    [Fact]
    public void NextLiveStream_PlaysTheNextStreamAlreadyMarkedLive()
    {
        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["wolf"] = true,
            ["bear"] = false,
            ["eagle"] = true
        };
        var categories = Catalog();
        Assert.Equal("eagle", CatalogMenuLayout.NextLiveStream(categories, availability, "wolf")?.Id);
        Assert.Equal("wolf", CatalogMenuLayout.NextLiveStream(categories, availability, "eagle")?.Id);
        Assert.Equal("wolf", CatalogMenuLayout.NextLiveStream(categories, availability, "bear")?.Id);
        Assert.Equal("wolf", CatalogMenuLayout.NextLiveStream(categories, availability, selectedStreamId: null)?.Id);

        var onlyCurrent = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { ["wolf"] = true };
        Assert.Null(CatalogMenuLayout.NextLiveStream(categories, onlyCurrent, "wolf"));
        Assert.Null(CatalogMenuLayout.NextLiveStream(categories, availability: null, "wolf"));
        Assert.Null(CatalogMenuLayout.NextLiveStream(categories, new Dictionary<string, bool>(), "wolf"));
    }
}
