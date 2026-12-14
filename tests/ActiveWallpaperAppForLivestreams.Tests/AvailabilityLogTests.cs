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

        Assert.Equal(new[] { "recent" }, due.Take(1).Select(stream => stream.Id).ToArray());
        Assert.Equal(
            new[] { "never", "offline" },
            due.Skip(1).Select(stream => stream.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void DueStreams_ShufflesWithinPreviouslyLiveAndTheRest()
    {
        var liveA = Stream("live-a");
        var liveB = Stream("live-b");
        var liveC = Stream("live-c");
        var restA = Stream("rest-a");
        var restB = Stream("rest-b");
        var fresh = Stream("fresh");
        var log = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["live-a"] = new("live-a", null, true, Now.AddMinutes(-30)),
            ["live-b"] = new("live-b", null, true, Now.AddMinutes(-40)),
            ["live-c"] = new("live-c", null, true, Now.AddMinutes(-16)),
            ["rest-a"] = new("rest-a", null, false, Now.AddMinutes(-30)),
            ["fresh"] = new("fresh", null, true, Now.AddMinutes(-2))
        };
        var streams = new[] { liveA, restA, liveB, restB, fresh, liveC };
        var liveIds = new HashSet<string>(StringComparer.Ordinal) { "live-a", "live-b", "live-c" };

        string OrderOf(int seed) =>
            string.Join(
                ",",
                CatalogAvailability.OrderDueStreams(
                    streams,
                    id => log.TryGetValue(id, out var check) ? check : null,
                    Now,
                    new Random(seed)).Select(stream => stream.Id));

        var first = OrderOf(1);
        Assert.Equal(first, OrderOf(1));
        var ids = first.Split(',');
        Assert.Equal(5, ids.Length);
        Assert.All(ids.Take(3), id => Assert.Contains(id, liveIds));
        Assert.Equal(new[] { "rest-a", "rest-b" }, ids.Skip(3).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain("fresh", ids, StringComparer.Ordinal);

        var distinctLiveOrders = Enumerable.Range(1, 12)
            .Select(seed => string.Join(",", OrderOf(seed).Split(',').Take(3)))
            .Distinct(StringComparer.Ordinal)
            .Count();
        Assert.True(distinctLiveOrders > 1);
    }

    [Fact]
    public void DueStreams_CheckSelectedOrQueuedLivestreamThenDustupsRecordings()
    {
        var queued = Stream("queued");
        var selected = Stream("selected");
        var episodeA = Recording("episodeAAAA");
        var episodeB = Recording("episodeBBBB");
        var otherChannel = Recording("episodeCCCC");
        otherChannel.ChannelId = "UCnot-dustups";
        var liveA = Stream("live-a");
        var liveB = Stream("live-b");
        var rest = Stream("rest");
        var freshEpisode = Recording("episodeDDDD");
        var log = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["selected"] = new("selected", null, false, Now.AddMinutes(-20)),
            ["live-a"] = new("live-a", null, true, Now.AddMinutes(-30)),
            ["live-b"] = new("live-b", null, true, Now.AddMinutes(-30)),
            [freshEpisode.Id] = new(freshEpisode.Id, freshEpisode.ChannelId, false, Now.AddMinutes(-2))
        };
        var streams = new[] { liveB, rest, selected, liveA, queued };
        var recordings = new[] { episodeB, otherChannel, episodeA, freshEpisode };

        string OrderOf(int seed) =>
            string.Join(
                ",",
                CatalogAvailability.OrderDueStreams(
                    streams,
                    id => log.TryGetValue(id, out var check) ? check : null,
                    Now,
                    new Random(seed),
                    new[] { queued.Id, selected.Id, episodeA.Id },
                    recordings).Select(stream => stream.Id));

        var first = OrderOf(1);
        Assert.Equal(first, OrderOf(1));
        var ids = first.Split(',');
        Assert.Equal(
            new[] { queued.Id, selected.Id, episodeB.Id, episodeA.Id },
            ids.Take(4).ToArray());
        Assert.Equal(new[] { "live-a", "live-b" }, ids.Skip(4).Take(2).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.Equal("rest", ids[^1]);
        Assert.DoesNotContain(otherChannel.Id, ids);
        Assert.DoesNotContain(freshEpisode.Id, ids);
        Assert.Equal(7, ids.Length);

        var liveOrders = Enumerable.Range(1, 12)
            .Select(seed => string.Join(",", OrderOf(seed).Split(',').Skip(4).Take(2)))
            .Distinct(StringComparer.Ordinal)
            .Count();
        Assert.True(liveOrders > 1);

        var recordingOrders = Enumerable.Range(1, 12)
            .Select(seed => string.Join(",", OrderOf(seed).Split(',').Skip(2).Take(2)))
            .Distinct(StringComparer.Ordinal)
            .Count();
        Assert.Equal(1, recordingOrders);
    }

    [Fact]
    public void SplitPriority_KeepsTheSelectedLivestreamAheadOfTheOtherList()
    {
        var queued = Stream("queued");
        var selected = Stream("selected");
        var live = Stream("live-a");
        var rest = Stream("rest");
        var due = new[] { queued, selected, live, rest };
        var groups = CatalogAvailability.SplitPriority(due, new[] { queued.Id, selected.Id });
        Assert.Equal(new[] { queued.Id, selected.Id }, groups.Priority.Select(stream => stream.Id).ToArray());
        Assert.Equal(new[] { live.Id, rest.Id }, groups.Others.Select(stream => stream.Id).ToArray());

        var freshSelected = CatalogAvailability.SplitPriority(
            new[] { live, rest },
            new[] { selected.Id });
        Assert.Empty(freshSelected.Priority);
        Assert.Equal(new[] { live.Id, rest.Id }, freshSelected.Others.Select(stream => stream.Id).ToArray());
    }

    [Fact]
    public void SweepSummary_CountsStreamsAndTheGapCadence()
    {
        Assert.Equal(TimeSpan.Zero, CatalogAvailability.ExpectedCheckDuration(0));
        Assert.Equal(CatalogAvailability.ProbeGap, CatalogAvailability.ExpectedCheckDuration(1));
        Assert.Equal(
            TimeSpan.FromTicks(CatalogAvailability.ProbeGap.Ticks * 4),
            CatalogAvailability.ExpectedCheckDuration(4));
        Assert.Equal("No streams to check.", CatalogAvailability.FormatSweepSummary(0));
        Assert.Equal(
            "1 stream to check. About 2 seconds until finished.",
            CatalogAvailability.FormatSweepSummary(1));
        Assert.Equal(
            "3 streams to check. About 6 seconds until finished.",
            CatalogAvailability.FormatSweepSummary(3));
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
        Assert.Equal(CatalogAvailability.RefreshInterval, CatalogAvailability.DisplayFreshness);
    }

    [Fact]
    public void LiveRecheck_DropsAFinishedOfflineMarkOnly()
    {
        Assert.True(CatalogAvailability.ShouldDropLiveNowMark(false));
        Assert.False(CatalogAvailability.ShouldDropLiveNowMark(true));
        Assert.False(CatalogAvailability.ShouldDropLiveNowMark(null));
    }

    [Fact]
    public void Menu_KeepsTheLastMarkUntilTheNextProbeFinishes()
    {
        var streams = new[] { Stream("live"), Stream("old"), Stream("off") };
        var log = new Dictionary<string, AvailabilityLog.Check>(StringComparer.OrdinalIgnoreCase)
        {
            ["live"] = new("live", "UC-live", true, Now.AddMinutes(-10)),
            ["old"] = new("old", "UC-old", true, Now.AddMinutes(-16)),
            ["off"] = new("off", null, false, Now.AddMinutes(-10))
        };

        var menu = CatalogAvailability.MenuAvailability(
            streams,
            id => log.TryGetValue(id, out var check) ? check : null,
            Now);

        Assert.NotNull(menu);
        Assert.True(menu!["live"]);
        Assert.False(menu["off"]);
        Assert.True(menu["old"]);

        log["old"] = new("old", "UC-old", false, Now);
        var afterProbe = CatalogAvailability.MenuAvailability(
            streams,
            id => log.TryGetValue(id, out var check) ? check : null,
            Now);
        Assert.False(afterProbe!["old"]);

        Assert.Null(CatalogAvailability.MenuAvailability(streams, _ => null, Now));
    }

    [Fact]
    public void SameMenuAvailability_MatchesKeysAndValues()
    {
        var left = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["live"] = true,
            ["off"] = false
        };
        var copy = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["off"] = false,
            ["live"] = true
        };

        Assert.True(CatalogAvailability.SameMenuAvailability(left, copy));
        Assert.True(CatalogAvailability.SameMenuAvailability(null, null));
        Assert.False(CatalogAvailability.SameMenuAvailability(null, left));
        Assert.False(CatalogAvailability.SameMenuAvailability(left, new Dictionary<string, bool> { ["live"] = false }));
        Assert.False(CatalogAvailability.MenuShowsALiveStream(null));
        Assert.False(CatalogAvailability.MenuShowsALiveStream(new Dictionary<string, bool> { ["off"] = false }));
        Assert.True(CatalogAvailability.MenuShowsALiveStream(left));
    }

    [Fact]
    public void ChannelLookup_ClearsPinnedSiblingWhenNothingIsOnAir()
    {
        var north = Pinned("international-wolf-center-north", "deRE0lmDDu4", WolfChannel);
        var channel = ChannelLive("international-wolf-center", WolfChannel);
        var other = Stream("other");
        var recording = new CatalogStream
        {
            Id = "recording:deRE0lmDDu4",
            Name = "Old broadcast",
            Url = "https://www.youtube.com/watch?v=deRE0lmDDu4",
            ChannelId = WolfChannel
        };
        var streams = new[] { north, channel, other, recording };

        var updates = CatalogAvailability.UpdatesForChannelLookup(streams, WolfChannel, liveVideoId: null);

        Assert.Equal(new[] { north.Id, channel.Id }, updates.Select(update => update.StreamId).ToArray());
        Assert.All(updates, update => Assert.False(update.Available));

        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            [north.Id] = true,
            [channel.Id] = true,
            [other.Id] = true
        };
        foreach (var update in updates)
        {
            availability[update.StreamId] = update.Available;
        }

        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Wildlife",
                FamilyFriendly = true,
                Streams = { north, channel, other }
            }
        };
        Assert.Equal("other", CatalogMenuLayout.FirstAvailableLiveStream(categories, availability)?.Id);
    }

    [Fact]
    public void ChannelLookup_MarksThePinnedVideoOnlyWhenItIsTheBroadcast()
    {
        var north = Pinned("international-wolf-center-north", "deRE0lmDDu4", WolfChannel);
        var channel = ChannelLive("international-wolf-center", WolfChannel);
        var streams = new[] { north, channel };

        var sameBroadcast = CatalogAvailability.UpdatesForChannelLookup(streams, WolfChannel, "deRE0lmDDu4");
        Assert.Equal(new[] { north.Id, channel.Id }, sameBroadcast.Select(update => update.StreamId).ToArray());
        Assert.All(sameBroadcast, update => Assert.True(update.Available));

        var otherBroadcast = CatalogAvailability.UpdatesForChannelLookup(streams, WolfChannel, "abcdefghijk");
        var onlyChannel = Assert.Single(otherBroadcast);
        Assert.Equal(channel.Id, onlyChannel.StreamId);
        Assert.True(onlyChannel.Available);

        Assert.Empty(CatalogAvailability.UpdatesForChannelLookup(streams, "  ", "deRE0lmDDu4"));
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
            Assert.Equal(Now.AddMinutes(1), log.Find("explore-live-nature-cams")!.Value.CheckedAt);
            var written = new AvailabilityLog(path);
            written.Load();
            Assert.Equal(Now.AddMinutes(1), written.Find("explore-live-nature-cams")!.Value.CheckedAt);
            log.Flush();

            var reloaded = new AvailabilityLog(path);
            reloaded.Load();
            var check = reloaded.Find("explore-live-nature-cams");
            Assert.NotNull(check);
            Assert.True(check.Value.Available);
            Assert.Equal("UC8NnosPOvXnm0O1u5YnLQiw", check.Value.ChannelId);
            Assert.Equal(Now.AddMinutes(1), check.Value.CheckedAt);
            Assert.Contains("explore-live-nature-cams", File.ReadAllText(path), StringComparison.Ordinal);

            Assert.True(log.Record("explore-live-nature-cams", "UC8NnosPOvXnm0O1u5YnLQiw", false, Now.AddMinutes(2)));
            var afterChange = new AvailabilityLog(path);
            afterChange.Load();
            Assert.False(afterChange.Find("explore-live-nature-cams")!.Value.Available);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Log_RetriesAFailedWriteOnTheNextFlush()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-availability-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, AvailabilityLog.FileName);
        try
        {
            var log = new AvailabilityLog(path);
            log.Load();
            Assert.True(log.Record("explore-live-nature-cams", "UC8NnosPOvXnm0O1u5YnLQiw", true, Now));
            File.SetAttributes(path, FileAttributes.ReadOnly);
            Assert.False(log.Record("explore-live-nature-cams", "UC8NnosPOvXnm0O1u5YnLQiw", true, Now.AddMinutes(1)));
            File.SetAttributes(path, FileAttributes.Normal);
            log.Flush();

            var reloaded = new AvailabilityLog(path);
            reloaded.Load();
            Assert.Equal(Now.AddMinutes(1), reloaded.Find("explore-live-nature-cams")!.Value.CheckedAt);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }

            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    private const string WolfChannel = "UCzWBhqMNwisIbGJx4HJ6Nyg";

    private static CatalogStream Recording(string videoId) => new()
    {
        Id = RecordedBroadcasts.IdPrefix + videoId,
        Name = videoId,
        Url = RecordedBroadcasts.WatchUrl(videoId),
        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
    };

    private static CatalogStream Stream(string id) => new()
    {
        Id = id,
        Name = id,
        Url = "https://www.youtube.com/@" + id + "/live",
        ChannelId = "UC-" + id
    };

    private static CatalogStream ChannelLive(string id, string channelId) => new()
    {
        Id = id,
        Name = id,
        Url = "https://www.youtube.com/@" + id + "/live",
        ChannelId = channelId
    };

    private static CatalogStream Pinned(string id, string videoId, string channelId) => new()
    {
        Id = id,
        Name = id,
        Url = "https://www.youtube.com/watch?v=" + videoId,
        ChannelId = channelId
    };
}
