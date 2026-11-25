using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class CheckProgressLogTests
{
    [Fact]
    public void WindowTitle_NamesTheProgressLog()
    {
        Assert.Equal("Livestream Checks Progress Log", CheckProgressLog.WindowTitle);
    }

    [Theory]
    [InlineData("Dust Ups Texas", true, "Dust Ups Texas — live")]
    [InlineData("Oregon Zoo", false, "Oregon Zoo — not live")]
    [InlineData("explore.org", null, "explore.org — could not check")]
    [InlineData("  ", null, "Stream — could not check")]
    public void FormatResult_NamesTheOutcome(string? name, bool? available, string expected)
    {
        Assert.Equal(expected, CheckProgressLog.FormatResult(name, available));
    }

    [Fact]
    public void FormatResult_AppendsDaytimeWhenTheZoneIsKnown()
    {
        const string daylight = "Central Time (US & Canada), UTC-6. Daytime there is about 5:00 AM–5:00 PM your time.";
        Assert.Equal(
            "Wolf — live " + daylight,
            CheckProgressLog.FormatResult("Wolf", true, daylight));
        Assert.Equal("Wolf — not live", CheckProgressLog.FormatResult("Wolf", false, "  "));
    }

    [Fact]
    public void Write_KeepsTheNewestLinesInOrder()
    {
        var log = new CheckProgressLog();
        var seen = new List<string>();
        log.Subscribe(seen.Add);

        for (var i = 0; i < CheckProgressLog.MaxLines + 5; i++)
        {
            log.Write($"line {i}");
        }

        var snapshot = log.Snapshot();
        Assert.Equal(CheckProgressLog.MaxLines, snapshot.Length);
        Assert.EndsWith("line 5", snapshot[0], StringComparison.Ordinal);
        Assert.EndsWith($"line {CheckProgressLog.MaxLines + 4}", snapshot[^1], StringComparison.Ordinal);
        Assert.Equal(CheckProgressLog.MaxLines + 5, seen.Count);
        Assert.EndsWith("line 0", seen[0], StringComparison.Ordinal);
        Assert.False(CheckProgressWindow.ShouldRebuildVisibleLog(CheckProgressLog.MaxLines - 1));
        Assert.True(CheckProgressWindow.ShouldRebuildVisibleLog(CheckProgressLog.MaxLines));
    }

    [Fact]
    public void FitToWorkArea_FillsThePrimaryWorkAreaAndStaysOnScreen()
    {
        var bottomTaskbar = CheckProgressWindow.FitToWorkArea(0, 0, 1920, 1040, 720, 420);
        Assert.Equal(600, bottomTaskbar.Left);
        Assert.Equal(0, bottomTaskbar.Top);
        Assert.Equal(720, bottomTaskbar.Width);
        Assert.Equal(1040, bottomTaskbar.Height);

        var topTaskbar = CheckProgressWindow.FitToWorkArea(0, 48, 1920, 1032, 720, 420);
        Assert.Equal(48, topTaskbar.Top);
        Assert.Equal(1032, topTaskbar.Height);

        var leftTaskbar = CheckProgressWindow.FitToWorkArea(62, 0, 1858, 1080, 720, 420);
        Assert.Equal(62 + ((1858 - 720) / 2d), leftTaskbar.Left);
        Assert.Equal(1080, leftTaskbar.Height);

        var narrow = CheckProgressWindow.FitToWorkArea(10, 20, 400, 300, 720, 420);
        Assert.Equal(10, narrow.Left);
        Assert.Equal(20, narrow.Top);
        Assert.Equal(400, narrow.Width);
        Assert.Equal(300, narrow.Height);

        Assert.Equal(1.5, CheckProgressWindow.WorkAreaDpiScale(1560, 1040));
        Assert.Equal(1, CheckProgressWindow.WorkAreaDpiScale(0, 1040));
    }

    [Fact]
    public void NextCheckMessage_UsesAClockWhenTheWaitIsLongerThanAMinute()
    {
        var now = new DateTime(2026, 11, 23, 18, 40, 0);
        Assert.Equal(
            "Next check starts in under a minute.",
            CheckProgressLog.NextCheckMessage(TimeSpan.FromSeconds(20), now));
        Assert.Equal(
            "Next check at 6:55 PM.",
            CheckProgressLog.NextCheckMessage(TimeSpan.FromMinutes(15), now));
        Assert.Equal(
            "Next check Tue at 6:40 PM.",
            CheckProgressLog.NextCheckMessage(TimeSpan.FromHours(24), now));
    }

    [Fact]
    public void SweepSummary_StaysAvailableToTheChecksWindow()
    {
        var log = new CheckProgressLog();
        Assert.Equal(CheckProgressLog.IdleSweepSummary, log.SweepSummary);
        var seen = new List<string>();
        log.SubscribeSweepSummary(seen.Add);
        log.SetSweepSummary("  4 streams to check. About 8 seconds until finished.  ");
        Assert.Equal("4 streams to check. About 8 seconds until finished.", log.SweepSummary);
        Assert.Equal(new[] { "4 streams to check. About 8 seconds until finished." }, seen);
        log.SetSweepSummary("   ");
        Assert.Single(seen);
    }
}
