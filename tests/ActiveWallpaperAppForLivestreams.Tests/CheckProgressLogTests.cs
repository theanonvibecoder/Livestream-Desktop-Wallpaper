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
    [InlineData("Dustups Ranch (Sierra Blanca, TX, USA)", true, "Dustups Ranch (Sierra Blanca, TX, USA) · live")]
    [InlineData("Oregon Zoo", false, "Oregon Zoo · not live")]
    [InlineData("explore.org", null, "explore.org · unknown")]
    [InlineData("  ", null, "Stream · unknown")]
    public void FormatResult_NamesTheOutcome(string? name, bool? available, string expected)
    {
        Assert.Equal(expected, CheckProgressLog.FormatResult(name, available));
    }

    [Theory]
    [InlineData("Dustups Ranch (Sierra Blanca, TX, USA)", true, 1, "Morning walk", "Pre-recorded · Dustups Ranch (Sierra Blanca, TX, USA) · Morning walk")]
    [InlineData("Dustups Ranch", true, 1, "  ", "Pre-recorded · Dustups Ranch · 1 video")]
    [InlineData("Dustups Ranch", true, 0, null, "Pre-recorded · Dustups Ranch · none")]
    [InlineData("Dustups Ranch", false, 3, null, "Pre-recorded · Dustups Ranch · unknown")]
    [InlineData("Dustups Ranch", true, 2, null, "Pre-recorded · Dustups Ranch · 2 videos")]
    [InlineData("  ", true, 1, "Sunrise", "Pre-recorded · Dustups Ranch · Sunrise")]
    public void FormatRecordingList_NamesTheDustupsList(string? name, bool completed, int count, string? title, string expected)
    {
        Assert.Equal(expected, CheckProgressLog.FormatRecordingList(name, completed, count, title));
    }

    [Fact]
    public void FormatResult_AppendsDaytimeWhenTheZoneIsKnown()
    {
        const string daylight = "Central · day 5:00 AM–5:00 PM";
        Assert.Equal(
            "Wolf · live · " + daylight,
            CheckProgressLog.FormatResult("Wolf", true, daylight));
        Assert.Equal("Wolf · not live", CheckProgressLog.FormatResult("Wolf", false, "  "));
        Assert.True(CheckProgressLog.FormatResult("Wolf", true, daylight).Length < 48);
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
        Assert.Matches(@"^\d{2}:\d{2}:\d{2} line 0$", seen[0]);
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

        Assert.Equal(0.5, CheckProgressWindow.OpenWidthFraction);
        Assert.Equal(960, CheckProgressWindow.OpenWidth(1920));
        Assert.Equal(0, CheckProgressWindow.OpenWidth(0));
        Assert.Equal(0, CheckProgressWindow.OpenWidth(double.NaN));
        var half = CheckProgressWindow.FitToWorkArea(0, 0, 1920, 1040, CheckProgressWindow.OpenWidth(1920), 420);
        Assert.Equal(960, half.Width);
        Assert.Equal(480, half.Left);
        Assert.Equal(0, half.Top);
        Assert.Equal(1040, half.Height);
        var sideTaskbar = CheckProgressWindow.FitToWorkArea(62, 0, 1858, 1080, CheckProgressWindow.OpenWidth(1920), 420);
        Assert.Equal(960, sideTaskbar.Width);
        Assert.Equal(1080, sideTaskbar.Height);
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
        Assert.Equal("No streams due.", CatalogAvailability.FormatSweepLogLine(0));
        Assert.Equal("3 streams · about 6 seconds.", CatalogAvailability.FormatSweepLogLine(3));
        Assert.Equal("Done · 2 live · 4 not live · 1 unknown.", CheckProgressLog.SweepFinishedMessage(2, 4, 1));
    }

    [Fact]
    public void LogFont_IsEmbeddedFigtree()
    {
        Assert.Equal("Figtree", CheckLogFont.FamilyName);
        var assembly = typeof(CheckLogFont).Assembly;
        using var resources = assembly.GetManifestResourceStream(assembly.GetName().Name + ".g.resources");
        Assert.NotNull(resources);
        using var reader = new System.Resources.ResourceReader(resources);
        Stream? font = null;
        foreach (System.Collections.DictionaryEntry entry in reader)
        {
            if (entry.Key is string key
                && key.Contains("figtree-regular.ttf", StringComparison.OrdinalIgnoreCase)
                && entry.Value is Stream stream)
            {
                font = stream;
                break;
            }
        }

        Assert.NotNull(font);
        using var copy = new MemoryStream();
        font.CopyTo(copy);
        var bytes = copy.ToArray();
        Assert.True(bytes.Length > 1000);
        Assert.Equal(0x00, bytes[0]);
        Assert.Equal(0x01, bytes[1]);
        Assert.Equal(0x00, bytes[2]);
        Assert.Equal(0x00, bytes[3]);
        var familyName = System.Text.Encoding.BigEndianUnicode.GetBytes(CheckLogFont.FamilyName);
        Assert.True(bytes.AsSpan().IndexOf(familyName) >= 0);

        var family = CheckLogFont.Create();
        Assert.Contains(CheckLogFont.FamilyName, family.Source, StringComparison.Ordinal);
    }
}
