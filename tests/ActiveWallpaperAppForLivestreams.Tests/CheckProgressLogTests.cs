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
}
