using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class AvailabilityLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DueStreams_CheckRecentlyAvailableFirstAndSkipFreshOnes()
    {
        var recent = Stream("recent");
        var fresh = Stream("fresh");
        var never = Stream("never");
        var offline = Stream("offline");
        var stillOff = Stream("still-off");
        var log = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["recent"] = new("recent", "UC-recent", true, Now.AddMinutes(-20)),
            ["fresh"] = new("fresh", "UC-fresh", true, Now.AddMinutes(-1)),
            ["offline"] = new("offline", "UC-off", false, Now.AddMinutes(-20)),
            ["still-off"] = new("still-off", "UC-still", false, Now.AddMinutes(-2))
        };

        var due = CatalogAvailability.OrderDueStreams(
            new[] { fresh, offline, never, recent, stillOff },
            id => log.TryGetValue(id, out var check) ? check : null,
            Now);

        Assert.Equal(new[] { "recent", "never", "offline" }, due.Select(stream => stream.Id).ToArray());
    }

    [Fact]
    public void Schedule_WaitsForTheIntervalAndDoesNotRetryFailuresImmediately()
    {
        var dueNow = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase);
        var streams = new[] { Stream("one") };
        Assert.Equal(
            CatalogAvailability.InitialProbeDelay,
            CatalogAvailability.DelayUntilNextProbe(startup: true, streams, id => null, Now));

        var fresh = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["one"] = new("one", null, true, Now.AddMinutes(-5))
        };
        var wait = CatalogAvailability.DelayUntilNextProbe(
            startup: true,
            streams,
            id => fresh.TryGetValue(id, out var check) ? check : null,
            Now);
        Assert.Equal(TimeSpan.FromMinutes(10), wait);

        var almostDue = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["one"] = new("one", null, true, Now - CatalogAvailability.RefreshInterval + TimeSpan.FromSeconds(5))
        };
        Assert.Equal(
            CatalogAvailability.InitialProbeDelay,
            CatalogAvailability.DelayUntilNextProbe(
                startup: true,
                streams,
                id => almostDue.TryGetValue(id, out var check) ? check : null,
                Now));

        Assert.Equal(
            CatalogAvailability.RefreshInterval,
            CatalogAvailability.DelayUntilNextProbe(startup: false, streams, id => null, Now));
        Assert.Equal(TimeSpan.FromMinutes(30), CatalogAvailability.DisplayFreshness);
    }

    [Fact]
    public void Menu_ShowsFreshResultsAndDropsStaleOnes()
    {
        var streams = new[] { Stream("live"), Stream("old"), Stream("off") };
        var log = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["live"] = new("live", "UC-live", true, Now.AddMinutes(-10)),
            ["old"] = new("old", "UC-old", true, Now.AddMinutes(-40)),
            ["off"] = new("off", null, false, Now.AddMinutes(-10))
        };

        var menu = CatalogAvailability.MenuAvailability(
            streams,
            id => log.TryGetValue(id, out var check) ? check : null,
            Now);

        Assert.NotNull(menu);
        Assert.True(menu!["live"]);
        Assert.False(menu["off"]);
        Assert.False(menu.ContainsKey("old"));

        Assert.Null(CatalogAvailability.MenuAvailability(streams, _ => null, Now));
    }

    [Fact]
    public void Log_SurvivesANewInstanceAndKeepsTheRecentAvailableStream()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-availability-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, AvailabilityLog.FileName);
        try
        {
            var log = new AvailabilityLog(path);
            log.Load();
            Assert.True(log.Record("explore-live-nature-cams", "UC8NnosPOvXnm0O1u5YnLQiw", true, Now));
            Assert.False(log.Record("explore-live-nature-cams", "UC8NnosPOvXnm0O1u5YnLQiw", true, Now.AddMinutes(1)));

            var reloaded = new AvailabilityLog(path);
            reloaded.Load();
            var check = reloaded.Find("explore-live-nature-cams");
            Assert.NotNull(check);
            Assert.True(check.Value.Available);
            Assert.Equal("UC8NnosPOvXnm0O1u5YnLQiw", check.Value.ChannelId);
            Assert.Equal(Now.AddMinutes(1), check.Value.CheckedAt);
            Assert.Contains("explore-live-nature-cams", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static CatalogStream Stream(string id) => new()
    {
        Id = id,
        Name = id,
        Url = "https://www.youtube.com/@" + id + "/live",
        ChannelId = "UC-" + id
    };
}
