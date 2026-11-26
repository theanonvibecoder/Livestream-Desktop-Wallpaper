using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class CatalogMenuLayoutTests
{
    [Fact]
    public void NoLiveStreamRow_ClearsTheDesktopWithoutACatalogStream()
    {
        var idle = CatalogMenuLayout.NoLiveStreamRow(selected: false);
        Assert.True(idle.ClearsLiveStream);
        Assert.Null(idle.Stream);
        Assert.False(idle.IsCurrent);
        Assert.Equal(CatalogMenuLayout.NoLiveStreamLabel, idle.Label);
        Assert.Equal(CatalogMenuLayout.NoLiveStreamToolTip, idle.ToolTip);

        var current = CatalogMenuLayout.NoLiveStreamRow(selected: true);
        Assert.True(current.IsCurrent);
        Assert.Equal(CatalogMenuLayout.NoLiveStreamLabel + "  (current)", current.Label);
    }

    [Fact]
    public void Build_PutsLiveStreamsInTheirOwnFolderAndSortsThemFirst()
    {
        var offline = Stream("offline", "Offline Cam");
        var live = Stream("live", "Live Cam");
        var unknown = Stream("unknown", "Unknown Cam");
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Habitat",
                FamilyFriendly = true,
                Streams = { offline, live, unknown }
            }
        };
        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["offline"] = false,
            ["live"] = true
        };

        var folders = CatalogMenuLayout.Build(categories, selectedStreamId: "live", availability);

        Assert.Equal(CatalogMenuLayout.LiveNowFolderName, folders[0].Name);
        var liveNow = Assert.Single(folders[0].Rows);
        Assert.Equal("live", liveNow.Stream?.Id);
        Assert.StartsWith(CatalogMenuLayout.LiveMark, liveNow.Label);
        Assert.Contains("(current)", liveNow.Label);
        Assert.Contains("Live now.", liveNow.ToolTip);

        var habitat = folders[1].Rows.Select(row => row.Stream!.Id).ToArray();
        Assert.Equal(new[] { "live", "offline", "unknown" }, habitat);
        Assert.Equal("Offline Cam", folders[1].Rows[1].Label);
        Assert.Contains("Not live right now.", folders[1].Rows[1].ToolTip);
        Assert.DoesNotContain("Not live", folders[1].Rows[2].ToolTip);
    }

    [Fact]
    public void FirstAvailableLiveStream_SkipsOfflineUnknownAndPreRecorded()
    {
        var recording = Stream(RecordedBroadcasts.IdPrefix + "abcdefghijk", "Saved broadcast");
        var later = Stream("later", "Later Cam");
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Other",
                FamilyFriendly = false,
                Streams = { Stream("hidden-live", "Hidden") }
            },
            new StreamCategory
            {
                Name = "Habitat",
                FamilyFriendly = true,
                Streams = { Stream("offline", "Offline Cam"), recording, later }
            },
            Category(Stream("next-category", "Next Cam"))
        };
        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["hidden-live"] = true,
            ["offline"] = false,
            [recording.Id] = true,
            ["later"] = true,
            ["next-category"] = true
        };

        Assert.Null(CatalogMenuLayout.FirstAvailableLiveStream(categories, availability: null));
        var first = CatalogMenuLayout.FirstAvailableLiveStream(categories, availability);
        Assert.Equal("later", first?.Id);
        Assert.False(CatalogMenuLayout.ShouldOfferFirstAvailableSwitch(first, "later"));
        Assert.True(CatalogMenuLayout.ShouldOfferFirstAvailableSwitch(first, "offline"));
        Assert.True(CatalogMenuLayout.ShouldOfferFirstAvailableSwitch(first, null));
        Assert.False(CatalogMenuLayout.ShouldOfferFirstAvailableSwitch(null, null));
        Assert.False(CatalogMenuLayout.ShouldEnableFirstAvailableSwitch(first, "later"));
        Assert.True(CatalogMenuLayout.ShouldEnableFirstAvailableSwitch(first, "offline"));
        Assert.True(CatalogMenuLayout.ShouldEnableFirstAvailableSwitch(null, null));
        Assert.True(CatalogMenuLayout.ShouldEnableFirstAvailableSwitch(null, "later"));
    }

    [Fact]
    public void FirstAvailableSwitch_StaysEnabledBeforeALiveMark()
    {
        Assert.True(CatalogMenuLayout.ChecksStillRunning(false, false, false));
        Assert.False(CatalogMenuLayout.ChecksStillRunning(false, false, true));
        Assert.True(CatalogMenuLayout.ChecksStillRunning(true, false, true));
        Assert.True(CatalogMenuLayout.ChecksStillRunning(true, true, true));
        Assert.False(CatalogMenuLayout.ChecksStillRunning(false, true, true));

        var live = Stream("later", "Later Cam");
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.WaitForCheck,
            CatalogMenuLayout.ChooseFirstAvailableAction(null, "later", checksStillRunning: true, lastCheckFailed: false));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.NoneLive,
            CatalogMenuLayout.ChooseFirstAvailableAction(null, "later", checksStillRunning: false, lastCheckFailed: false));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.CheckDidNotFinish,
            CatalogMenuLayout.ChooseFirstAvailableAction(null, "later", checksStillRunning: false, lastCheckFailed: true));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.CheckDidNotFinish,
            CatalogMenuLayout.ChooseFirstAvailableAction(
                null,
                null,
                checksStillRunning: false,
                lastCheckFailed: false,
                checkHadNoAnswers: true));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.SwitchNow,
            CatalogMenuLayout.ChooseFirstAvailableAction(live, "other", checksStillRunning: true, lastCheckFailed: false));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.AlreadyPlaying,
            CatalogMenuLayout.ChooseFirstAvailableAction(live, "later", checksStillRunning: false, lastCheckFailed: true));

        Assert.Equal(
            CatalogMenuLayout.FirstAvailableWaitingMessage,
            CatalogMenuLayout.FirstAvailableResultMessage(CatalogMenuLayout.FirstAvailableChoice.WaitForCheck, null));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableNoneMessage,
            CatalogMenuLayout.FirstAvailableResultMessage(CatalogMenuLayout.FirstAvailableChoice.NoneLive, null));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableCheckFailedMessage,
            CatalogMenuLayout.FirstAvailableResultMessage(CatalogMenuLayout.FirstAvailableChoice.CheckDidNotFinish, null));
        Assert.Equal(
            "Already playing Later Cam.",
            CatalogMenuLayout.FirstAvailableResultMessage(CatalogMenuLayout.FirstAvailableChoice.AlreadyPlaying, live));
        Assert.Equal(
            string.Empty,
            CatalogMenuLayout.FirstAvailableResultMessage(CatalogMenuLayout.FirstAvailableChoice.SwitchNow, live));
        Assert.Contains(
            "first one found",
            CatalogMenuLayout.FirstAvailableToolTip(null, null, checksStillRunning: true, lastCheckFailed: false),
            StringComparison.Ordinal);
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableNoneToolTip,
            CatalogMenuLayout.FirstAvailableToolTip(null, null, checksStillRunning: false, lastCheckFailed: false));
        Assert.Contains(
            "Play Later Cam",
            CatalogMenuLayout.FirstAvailableToolTip(live, "other", checksStillRunning: true, lastCheckFailed: false),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AutoSwitch_HoldsAPartialPictureUntilTheCatalogSweepFinishes()
    {
        Assert.True(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: false,
            CatalogMenuLayout.FirstAvailableChoice.NoneLive));
        Assert.True(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: false,
            CatalogMenuLayout.FirstAvailableChoice.AlreadyPlaying));
        Assert.True(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: false,
            CatalogMenuLayout.FirstAvailableChoice.CheckDidNotFinish));
        Assert.False(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: false,
            CatalogMenuLayout.FirstAvailableChoice.SwitchNow));
        Assert.False(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: false,
            CatalogMenuLayout.FirstAvailableChoice.WaitForCheck));
        Assert.False(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: true,
            CatalogMenuLayout.FirstAvailableChoice.NoneLive));
        Assert.False(CatalogMenuLayout.ShouldHoldAutoSwitch(
            sweepCompleted: true,
            CatalogMenuLayout.FirstAvailableChoice.AlreadyPlaying));
    }

    [Fact]
    public void StartupWait_KeepsTheCheckOpenUntilTheCatalogSweepFinishes()
    {
        Assert.True(CatalogMenuLayout.StartupWaitKeepsCheckOpen(startupWaitOpen: true, sweepCompleted: false));
        Assert.False(CatalogMenuLayout.StartupWaitKeepsCheckOpen(startupWaitOpen: true, sweepCompleted: true));
        Assert.False(CatalogMenuLayout.StartupWaitKeepsCheckOpen(startupWaitOpen: false, sweepCompleted: false));
        Assert.Equal(
            CatalogMenuLayout.FirstAvailableChoice.WaitForCheck,
            CatalogMenuLayout.ChooseFirstAvailableAction(
                null,
                "dustups-texas",
                checksStillRunning: true,
                lastCheckFailed: false,
                checkHadNoAnswers: false));
    }

    [Fact]
    public void Build_ShowsCheckingUntilAResultExists()
    {
        var folders = CatalogMenuLayout.Build(
            new[] { Category(Stream("a", "A")) },
            selectedStreamId: null,
            availability: null);

        var placeholder = Assert.Single(folders[0].Rows);
        Assert.Null(placeholder.Stream);
        Assert.Equal(CatalogMenuLayout.CheckingMessage, placeholder.Label);
    }

    [Fact]
    public void Build_DistinguishesNoneLiveFromAFailedCheck()
    {
        var category = new[] { Category(Stream("a", "A")) };

        var none = CatalogMenuLayout.Build(category, null, new Dictionary<string, bool> { ["a"] = false });
        Assert.Equal(CatalogMenuLayout.NoneLiveMessage, Assert.Single(none[0].Rows).Label);

        var failed = CatalogMenuLayout.Build(category, null, new Dictionary<string, bool>());
        Assert.Equal(CatalogMenuLayout.CheckFailedMessage, Assert.Single(failed[0].Rows).Label);
    }

    [Fact]
    public void Build_ShowsALiveStreamBeforeTheSweepFinishes()
    {
        var category = new[]
        {
            new StreamCategory
            {
                Name = "Habitat",
                FamilyFriendly = true,
                Streams = { Stream("a", "A"), Stream("b", "B") }
            }
        };
        var partial = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { ["a"] = true };

        var during = CatalogMenuLayout.Build(category, null, partial, sweepInProgress: true);

        var live = Assert.Single(during[0].Rows);
        Assert.Equal("a", live.Stream?.Id);
        Assert.StartsWith(CatalogMenuLayout.LiveMark, live.Label);
        Assert.True(CatalogAvailability.ShouldRefreshMenuAfterProbe(availableFlagChanged: false));
        Assert.True(CatalogAvailability.ShouldRefreshMenuAfterProbe(availableFlagChanged: true));
    }

    [Fact]
    public void Build_StaysOnCheckingUntilTheSweepFinishes()
    {
        var category = new[] { Category(Stream("a", "A")) };
        var partial = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { ["a"] = false };

        var during = CatalogMenuLayout.Build(category, null, partial, sweepInProgress: true);
        Assert.Equal(CatalogMenuLayout.CheckingMessage, Assert.Single(during[0].Rows).Label);

        var done = CatalogMenuLayout.Build(category, null, partial, sweepInProgress: false);
        Assert.Equal(CatalogMenuLayout.NoneLiveMessage, Assert.Single(done[0].Rows).Label);
    }

    [Fact]
    public void AvailabilityProbe_StaysOffTheUiLock()
    {
        Assert.InRange(CatalogAvailability.RefreshInterval, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20));
        Assert.Equal(1, CatalogAvailability.ProbeParallelism);
        Assert.InRange(CatalogAvailability.ProbeGap, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3));
        Assert.InRange(CatalogAvailability.InitialProbeDelay, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));

        var frequency = CatalogAvailability.FormatCheckFrequency();
        Assert.Contains(
            $"One stream at a time, {CatalogAvailability.FormatDuration(CatalogAvailability.ProbeGap)} apart.",
            frequency,
            StringComparison.Ordinal);
        Assert.Contains(
            $"Each stream is checked again after {CatalogAvailability.FormatDuration(CatalogAvailability.RefreshInterval)}.",
            frequency,
            StringComparison.Ordinal);
        Assert.Contains(
            $"The next sweep starts {CatalogAvailability.FormatDuration(CatalogAvailability.RefreshInterval)} after the last one.",
            frequency,
            StringComparison.Ordinal);
        Assert.Contains(
            $"The first sweep waits {CatalogAvailability.FormatDuration(CatalogAvailability.InitialProbeDelay)} after startup when a stream is due.",
            frequency,
            StringComparison.Ordinal);
        Assert.Contains(
            "When every saved check is still fresh, it waits until the soonest one expires.",
            frequency,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 0, 0, "1 second")]
    [InlineData(2, 0, 0, "2 seconds")]
    [InlineData(20, 0, 0, "20 seconds")]
    [InlineData(0, 1, 0, "1 minute")]
    [InlineData(0, 15, 0, "15 minutes")]
    [InlineData(0, 0, 1, "1 hour")]
    public void FormatDuration_UsesWholeUnits(int seconds, int minutes, int hours, string expected)
    {
        var span = new TimeSpan(hours, minutes, seconds);
        Assert.Equal(expected, CatalogAvailability.FormatDuration(span));
    }

    [Fact]
    public void HasOtherLiveStream_IgnoresTheSelectedStreamAndOfflineRows()
    {
        var categories = new[]
        {
            new StreamCategory
            {
                Name = "Habitat",
                FamilyFriendly = true,
                Streams =
                {
                    Stream("previous", "Previous Cam"),
                    Stream("picked", "Picked Cam"),
                    Stream("offline", "Offline Cam")
                }
            }
        };
        var availability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["previous"] = true,
            ["picked"] = false,
            ["offline"] = false
        };

        Assert.True(CatalogMenuLayout.HasOtherLiveStream(categories, availability, "picked"));
        Assert.False(CatalogMenuLayout.HasOtherLiveStream(categories, availability, "previous"));
        Assert.False(CatalogMenuLayout.HasOtherLiveStream(categories, availability: null, "picked"));
    }

    private static StreamCategory Category(CatalogStream stream) => new()
    {
        Name = "Habitat",
        FamilyFriendly = true,
        Streams = { stream }
    };

    private static CatalogStream Stream(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Url = "https://www.youtube.com/watch?v=deRE0lmDDu4",
        Notes = "notes"
    };
}
