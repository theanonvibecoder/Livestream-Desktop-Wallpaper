using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class RecordedBroadcastTests
{
    private const string ChannelId = "UCuoNAKa3P0QR1Lw9QdpmoVg";

    [Fact]
    public void Read_KeepsCompletedBroadcastsAndSkipsLiveAndUpcoming()
    {
        var html = """
            <html>ytInitialPlayerResponse
            "thumbnailBadgeViewModel":{"text":"LIVE","badgeStyle":"THUMBNAIL_OVERLAY_BADGE_STYLE_LIVE","animationActivationTargetId":"abcdefghijk"}
            "lockupMetadataViewModel":{"title":{"content":"Live now cam"}
            "contentId":"abcdefghijk","contentType":"LOCKUP_CONTENT_TYPE_VIDEO"
            "thumbnailBadgeViewModel":{"text":"Upcoming","badgeStyle":"THUMBNAIL_OVERLAY_BADGE_STYLE_DEFAULT","animationActivationTargetId":"bbbbbbbbbbb"}
            "lockupMetadataViewModel":{"title":{"content":"Soon"}
            "contentId":"bbbbbbbbbbb","contentType":"LOCKUP_CONTENT_TYPE_VIDEO"
            "thumbnailBadgeViewModel":{"text":"1:58:06","badgeStyle":"THUMBNAIL_OVERLAY_BADGE_STYLE_DEFAULT","animationActivationTargetId":"ccccccccccc"}
            "lockupMetadataViewModel":{"title":{"content":"SafariLIVE Sunrise \u0026 repeat"}
            "title":{"content":"Share"}
            "contentId":"ccccccccccc","contentType":"LOCKUP_CONTENT_TYPE_VIDEO"
            </html>
            """;

        var parsed = RecordedBroadcasts.Read(html);

        Assert.True(parsed.Completed);
        var video = Assert.Single(parsed.Videos);
        Assert.Equal("ccccccccccc", video.VideoId);
        Assert.Equal("SafariLIVE Sunrise & repeat", video.Title);

        var lives = RecordedBroadcasts.ReadLive(html);
        Assert.True(lives.Completed);
        var live = Assert.Single(lives.Videos);
        Assert.Equal("abcdefghijk", live.VideoId);
        Assert.Equal("Live now cam", live.Title);
    }

    [Fact]
    public void Read_DoesNotTreatAShellPageAsAnEmptyList()
    {
        var parsed = RecordedBroadcasts.Read("<html>ytInitialData only</html>");

        Assert.False(parsed.Completed);
        Assert.Empty(parsed.Videos);
    }

    [Fact]
    public void Read_StopsAfterEightRecordings()
    {
        var html = new System.Text.StringBuilder("<html>ytInitialPlayerResponse");
        for (var i = 0; i < 10; i++)
        {
            var id = "video" + i.ToString("00") + "xxxx";
            html.Append(
                $"\"text\":\"{i + 1}:00\",\"badgeStyle\":\"THUMBNAIL_OVERLAY_BADGE_STYLE_DEFAULT\",\"animationActivationTargetId\":\"{id}\"");
            html.Append($"\"lockupMetadataViewModel\":{{\"title\":{{\"content\":\"Recording {i}\"");
            html.Append($"\"contentId\":\"{id}\",\"contentType\":\"LOCKUP_CONTENT_TYPE_VIDEO\"");
        }

        html.Append("</html>");
        var parsed = RecordedBroadcasts.Read(html.ToString());

        Assert.Equal(RecordedBroadcasts.MaxPerChannel, parsed.Videos.Count);
        Assert.Equal("Recording 0", parsed.Videos[0].Title);
    }

    [Fact]
    public void DistinctChannels_UsesTheDustupsLiveNameOnce()
    {
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Wildlife",
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "clip",
                        Name = "Ranch clip",
                        Url = "https://www.youtube.com/watch?v=deRE0lmDDu4",
                        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
                    },
                    new CatalogStream
                    {
                        Id = "dustups-texas",
                        Name = "Dustups Ranch (Sierra Blanca, TX, USA)",
                        Url = "https://www.youtube.com/@dustupstexas/live",
                        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
                    },
                    new CatalogStream
                    {
                        Id = "wolves",
                        Name = "Wolf Center",
                        Url = "https://www.youtube.com/@wolves/live",
                        ChannelId = ChannelId
                    }
                }
            }
        };

        var slot = Assert.Single(RecordedBroadcasts.DistinctChannels(categories));

        Assert.Equal("Dustups Ranch (Sierra Blanca, TX, USA)", slot.Name);
        Assert.Equal(RecordedBroadcasts.DustupsRanchChannelId, slot.ChannelId);
    }

    [Fact]
    public void DistinctChannels_ListsOnlyDustupsRanchFromTheCatalog()
    {
        var service = new StreamCatalogService();
        var explore = service.FamilyFriendlyCategories
            .SelectMany(category => category.Streams)
            .Single(stream => stream.Id == "explore-org");
        Assert.Equal("explore.org", explore.Name);

        var slots = RecordedBroadcasts.DistinctChannels(service.FamilyFriendlyCategories);
        var slot = Assert.Single(slots);

        Assert.Equal(RecordedBroadcasts.DustupsRanchChannelId, slot.ChannelId);
        Assert.Equal("Dustups Ranch (Sierra Blanca, TX, USA)", slot.Name);
        Assert.DoesNotContain(slots, listed => listed.ChannelId == explore.ChannelId);
        Assert.Contains(
            service.FamilyFriendlyCategories.SelectMany(category => category.Streams),
            stream => stream.Id == "explore-africa");
    }

    [Fact]
    public void DistinctChannels_KeepsOnlyShaunsDustupsRanch()
    {
        const string otherChannel = "UCtS1N_L0t-q04aAS642vT-A";
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Wildlife",
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "dustups-texas",
                        Name = "Dustups Ranch (Sierra Blanca, TX, USA)",
                        Url = "https://www.youtube.com/@dustupstexas/live",
                        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
                    },
                    new CatalogStream
                    {
                        Id = "dustups-other",
                        Name = "Dustups Somewhere",
                        Url = "https://www.youtube.com/@other/live",
                        ChannelId = otherChannel
                    },
                    new CatalogStream
                    {
                        Id = "wolves",
                        Name = "Wolf Center",
                        Url = "https://www.youtube.com/@wolves/live",
                        ChannelId = ChannelId
                    }
                }
            },
            new StreamCategory
            {
                Name = "Dustups",
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "morning",
                        Name = "Morning",
                        Url = "https://www.youtube.com/@morning/live",
                        ChannelId = otherChannel
                    }
                }
            }
        };

        var slots = RecordedBroadcasts.DistinctChannels(categories);
        var slot = Assert.Single(slots);

        Assert.Equal(RecordedBroadcasts.DustupsRanchChannelId, slot.ChannelId);
        Assert.Equal("Dustups Ranch (Sierra Blanca, TX, USA)", slot.Name);
        Assert.DoesNotContain(slots, listed => listed.ChannelId == otherChannel);
        Assert.DoesNotContain(slots, listed => listed.ChannelId == ChannelId);

        var service = new StreamCatalogService();
        var live = service.FindById("dustups-texas");
        Assert.Equal(RecordedBroadcasts.DustupsRanchChannelId, live?.ChannelId);
        Assert.Contains(
            RecordedBroadcasts.DistinctChannels(service.FamilyFriendlyCategories),
            slot => slot.ChannelId == RecordedBroadcasts.DustupsRanchChannelId);
    }

    [Fact]
    public void ChooseNext_ChecksNewChannelsBeforeAStaleOne()
    {
        var fresh = Slot("UCaaaaaaaaaaaaaaaaaaaaaa", "Fresh", 0);
        var stale = Slot("UCbbbbbbbbbbbbbbbbbbbbbb", "Stale", 1);
        var failed = Slot("UCcccccccccccccccccccccc", "Failed", 2);
        var now = DateTimeOffset.Parse("2026-11-24T02:00:00Z");
        RecordedBroadcastLog.Entry? Find(string channelId)
        {
            if (channelId == fresh.ChannelId)
            {
                return new RecordedBroadcastLog.Entry(channelId, true, now.AddHours(-1), Array.Empty<RecordedBroadcasts.Video>());
            }

            if (channelId == failed.ChannelId)
            {
                return new RecordedBroadcastLog.Entry(channelId, false, now.AddHours(-2), Array.Empty<RecordedBroadcasts.Video>());
            }

            return null;
        }

        var next = RecordedBroadcasts.ChooseNext(new[] { fresh, stale, failed }, Find, now);

        Assert.Equal(stale.ChannelId, next?.ChannelId);
    }

    [Fact]
    public void IsAllowed_RejectsARecordingOutsideTheCatalog()
    {
        var categories = new[]
        {
            new StreamCategory
            {
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "dustups-texas",
                        Name = "Dustups Ranch (Sierra Blanca, TX, USA)",
                        Url = "https://www.youtube.com/@dustupstexas/live",
                        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
                    }
                }
            }
        };
        var allowed = RecordedBroadcasts.ToStream(
            Slot(RecordedBroadcasts.DustupsRanchChannelId, "Dustups Ranch (Sierra Blanca, TX, USA)", 0),
            new RecordedBroadcasts.Video("ccccccccccc", "Sunrise"));
        var other = RecordedBroadcasts.ToStream(
            Slot(ChannelId, "Cam", 1),
            new RecordedBroadcasts.Video("ddddddddddd", "Other video"));

        Assert.True(RecordedBroadcasts.IsAllowed(allowed, categories));
        Assert.False(RecordedBroadcasts.IsAllowed(other, categories));
    }

    [Fact]
    public void IsAllowed_RejectsChannelsThePreRecordedMenuOmits()
    {
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Wildlife",
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "explore-org",
                        Name = "explore.org",
                        Url = "https://www.youtube.com/@explore/live",
                        ChannelId = "UC-zurjw5Z2hYYtBR1cO4FHA"
                    },
                    new CatalogStream
                    {
                        Id = "dustups-other",
                        Name = "Dustups Somewhere",
                        Url = "https://www.youtube.com/@other/live",
                        ChannelId = "UCtS1N_L0t-q04aAS642vT-A"
                    },
                    new CatalogStream
                    {
                        Id = "dustups-texas",
                        Name = "Dustups Ranch (Sierra Blanca, TX, USA)",
                        Url = "https://www.youtube.com/@dustupstexas/live",
                        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
                    }
                }
            }
        };

        Assert.False(RecordedBroadcasts.IsAllowed(
            RecordedBroadcasts.ToStream(
                Slot("UC-zurjw5Z2hYYtBR1cO4FHA", "explore.org", 0),
                new RecordedBroadcasts.Video("eeeeeeeeeee", "Skate")),
            categories));
        Assert.False(RecordedBroadcasts.IsAllowed(
            RecordedBroadcasts.ToStream(
                Slot("UCtS1N_L0t-q04aAS642vT-A", "Dustups Somewhere", 1),
                new RecordedBroadcasts.Video("fffffffffff", "Water")),
            categories));
        Assert.True(RecordedBroadcasts.IsAllowed(
            RecordedBroadcasts.ToStream(
                Slot(RecordedBroadcasts.DustupsRanchChannelId, "Dustups Ranch (Sierra Blanca, TX, USA)", 2),
                new RecordedBroadcasts.Video("ggggggggggg", "Ranch")),
            categories));
    }

    [Fact]
    public void FindTitle_IgnoresAChannelThatIsNotEligible()
    {
        var path = Path.Combine(Path.GetTempPath(), "aw-prerecorded-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var log = new RecordedBroadcastLog(path);
            log.Record(
                "UC-zurjw5Z2hYYtBR1cO4FHA",
                new[] { new RecordedBroadcasts.Video("eeeeeeeeeee", "Skate") },
                DateTimeOffset.Parse("2026-11-23T20:00:00Z"));
            log.Record(
                ChannelId,
                new[] { new RecordedBroadcasts.Video("ccccccccccc", "Sunrise") },
                DateTimeOffset.Parse("2026-11-23T20:00:00Z"));

            Assert.Equal("Skate", log.FindTitle("https://www.youtube.com/watch?v=eeeeeeeeeee"));
            Assert.Null(log.FindTitle(
                "https://www.youtube.com/watch?v=eeeeeeeeeee",
                new[] { ChannelId }));
            Assert.Equal("Sunrise", log.FindTitle(
                "https://www.youtube.com/watch?v=ccccccccccc",
                new[] { ChannelId }));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Log_RoundTripsAndKeepsLinksWhenALaterCheckFails()
    {
        var path = Path.Combine(Path.GetTempPath(), "aw-prerecorded-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var log = new RecordedBroadcastLog(path);
            Assert.True(log.Record(
                ChannelId,
                new[] { new RecordedBroadcasts.Video("ccccccccccc", "Sunrise") },
                DateTimeOffset.Parse("2026-11-23T20:00:00Z")));
            Assert.False(log.Record(
                ChannelId,
                new[] { new RecordedBroadcasts.Video("ccccccccccc", "Sunrise") },
                DateTimeOffset.Parse("2026-11-23T20:30:00Z")));
            Assert.True(log.Record(
                ChannelId,
                new[] { new RecordedBroadcasts.Video("ccccccccccc", "Sunset") },
                DateTimeOffset.Parse("2026-11-23T20:45:00Z")));
            log.Record(
                ChannelId,
                new[] { new RecordedBroadcasts.Video("ccccccccccc", "Sunrise") },
                DateTimeOffset.Parse("2026-11-23T20:50:00Z"));
            log.RecordFailure(ChannelId, DateTimeOffset.Parse("2026-11-23T21:00:00Z"));

            var reloaded = new RecordedBroadcastLog(path);
            reloaded.Load();
            var entry = reloaded.Find(ChannelId);

            Assert.NotNull(entry);
            Assert.False(entry.Value.Succeeded);
            var video = Assert.Single(entry.Value.Videos);
            Assert.Equal("Sunrise", video.Title);
            Assert.Equal("Sunrise", reloaded.FindTitle("https://www.youtube.com/watch?v=ccccccccccc"));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Build_ListsAShortPreRecordedListUnderTheFolder()
    {
        var slot = Slot(RecordedBroadcasts.DustupsRanchChannelId, "Dustups Ranch (Sierra Blanca, TX, USA)", 0);
        var current = RecordedBroadcasts.ToStream(slot, new RecordedBroadcasts.Video("ccccccccccc", "Ranch morning"));
        var later = RecordedBroadcasts.ToStream(slot, new RecordedBroadcasts.Video("ddddddddddd", "Evening"));
        var menu = new RecordedBroadcasts.Menu
        {
            ScanFinished = true,
            Channels = new[]
            {
                new RecordedBroadcasts.MenuChannel
                {
                    CategoryName = "Wildlife & Habitat Restoration",
                    ChannelName = "Dustups Ranch (Sierra Blanca, TX, USA)",
                    Recordings = new[] { current, later }
                }
            }
        };

        var folders = CatalogMenuLayout.Build(
            new[] { Category() },
            selectedStreamId: null,
            availability: null,
            recorded: menu,
            selectedRecordingUrl: current.Url);

        Assert.Equal("Habitat", folders[1].Name);
        var pre = folders[^1];
        Assert.Equal(CatalogMenuLayout.PreRecordedFolderName, pre.Name);
        Assert.Empty(pre.Children);
        Assert.Equal(2, pre.Rows.Count);
        Assert.Contains("(current)", pre.Rows[0].Label);
        Assert.Equal(current.Url, pre.Rows[0].Stream?.Url);
        Assert.Equal("Evening", pre.Rows[1].Label);
        Assert.Equal(later.Url, pre.Rows[1].Stream?.Url);
    }

    [Fact]
    public void Build_NestsALongPreRecordedListUnderTheChannel()
    {
        var slot = Slot(RecordedBroadcasts.DustupsRanchChannelId, "Dustups Ranch (Sierra Blanca, TX, USA)", 0);
        var recordings = Enumerable.Range(0, CatalogMenuLayout.ShortPreRecordedList + 1)
            .Select(index => RecordedBroadcasts.ToStream(
                slot,
                new RecordedBroadcasts.Video(index.ToString("x11"), "Episode " + index.ToString())))
            .ToArray();
        var menu = new RecordedBroadcasts.Menu
        {
            ScanFinished = true,
            Channels = new[]
            {
                new RecordedBroadcasts.MenuChannel
                {
                    CategoryName = "Wildlife & Habitat Restoration",
                    ChannelName = "Dustups Ranch (Sierra Blanca, TX, USA)",
                    Recordings = recordings
                }
            }
        };

        var folders = CatalogMenuLayout.Build(
            new[] { Category() },
            selectedStreamId: null,
            availability: null,
            recorded: menu,
            selectedRecordingUrl: recordings[0].Url);

        var pre = folders[^1];
        Assert.Equal(CatalogMenuLayout.PreRecordedFolderName, pre.Name);
        Assert.Empty(pre.Rows);
        var habitat = Assert.Single(pre.Children);
        Assert.Equal("Wildlife & Habitat Restoration", habitat.Name);
        var channel = Assert.Single(habitat.Children);
        Assert.Equal("Dustups Ranch (Sierra Blanca, TX, USA)", channel.Name);
        Assert.Equal(recordings.Length, channel.Rows.Count);
        Assert.Contains("(current)", channel.Rows[0].Label);
        Assert.Equal(recordings[^1].Url, channel.Rows[^1].Stream?.Url);
    }

    [Fact]
    public void ToMenu_KeepsLookingUntilEveryChannelHasBeenRead()
    {
        var done = Slot(ChannelId, "Africam", 0);
        var waiting = Slot("UCbbbbbbbbbbbbbbbbbbbbbb", "Other", 1);
        var now = DateTimeOffset.Parse("2026-11-24T02:00:00Z");
        RecordedBroadcastLog.Entry? Find(string channelId) =>
            channelId == done.ChannelId
                ? new RecordedBroadcastLog.Entry(channelId, true, now, Array.Empty<RecordedBroadcasts.Video>())
                : null;

        var partial = RecordedBroadcasts.ToMenu(new[] { done, waiting }, Find);
        Assert.False(partial.ScanFinished);
        Assert.Empty(partial.Channels);

        var full = RecordedBroadcasts.ToMenu(new[] { done }, Find);
        Assert.True(full.ScanFinished);

        var folders = CatalogMenuLayout.Build(
            new[] { Category() },
            selectedStreamId: null,
            availability: null,
            recorded: partial);
        Assert.Equal(CatalogMenuLayout.PreRecordedLookingMessage, Assert.Single(folders[^1].Rows).Label);

        var finished = CatalogMenuLayout.Build(
            new[] { Category() },
            selectedStreamId: null,
            availability: null,
            recorded: full);
        Assert.Equal(CatalogMenuLayout.PreRecordedNoneMessage, Assert.Single(finished[^1].Rows).Label);
    }

    [Fact]
    public void Build_SaysItIsLookingUntilAStreamsPageHasBeenRead()
    {
        var folders = CatalogMenuLayout.Build(
            new[] { Category() },
            selectedStreamId: null,
            availability: null,
            recorded: new RecordedBroadcasts.Menu());

        var pre = folders[^1];
        Assert.Equal(CatalogMenuLayout.PreRecordedLookingMessage, Assert.Single(pre.Rows).Label);
        Assert.Empty(pre.Children);
    }

    private static RecordedBroadcasts.ChannelSlot Slot(string channelId, string name, int index) =>
        new(channelId, name, "Habitat", index);

    private static StreamCategory Category() => new()
    {
        Name = "Habitat",
        FamilyFriendly = true,
        Streams =
        {
            new CatalogStream
            {
                Id = "a",
                Name = "A",
                Url = "https://www.youtube.com/watch?v=deRE0lmDDu4",
                ChannelId = ChannelId
            }
        }
    };
}
