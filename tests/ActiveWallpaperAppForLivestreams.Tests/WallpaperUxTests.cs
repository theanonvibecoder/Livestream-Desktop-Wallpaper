using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WallpaperUxTests
{
    [Fact]
    public void Hold_NamesSleepAheadOfAGameAndAGameAheadOfQuietHours()
    {
        Assert.Equal(PlaybackHold.Kind.Sleep, PlaybackHold.Choose(sessionLocked: true, gameHold: true, quietHours: true));
        Assert.Equal(PlaybackHold.Kind.Game, PlaybackHold.Choose(sessionLocked: false, gameHold: true, quietHours: true));
        Assert.Equal(PlaybackHold.Kind.QuietHours, PlaybackHold.Choose(sessionLocked: false, gameHold: false, quietHours: true));
        Assert.Equal(PlaybackHold.Kind.None, PlaybackHold.Choose(sessionLocked: false, gameHold: false, quietHours: false));
        Assert.Equal("Paused for a game: Wolf", PlaybackHold.StatusLine(PlaybackHold.Kind.Game, userPaused: false, "Wolf"));
        Assert.Equal("Paused for quiet hours: Wolf", PlaybackHold.StatusLine(PlaybackHold.Kind.QuietHours, userPaused: true, "Wolf"));
    }

    [Theory]
    [InlineData(false, 22 * 60, 7 * 60, 23 * 60, false)]
    [InlineData(true, 22 * 60, 7 * 60, 22 * 60, true)]
    [InlineData(true, 22 * 60, 7 * 60, 23 * 60 + 30, true)]
    [InlineData(true, 22 * 60, 7 * 60, 30, true)]
    [InlineData(true, 22 * 60, 7 * 60, 7 * 60, false)]
    [InlineData(true, 22 * 60, 7 * 60, 12 * 60, false)]
    [InlineData(true, 9 * 60, 17 * 60, 9 * 60, true)]
    [InlineData(true, 9 * 60, 17 * 60, 16 * 60 + 59, true)]
    [InlineData(true, 9 * 60, 17 * 60, 17 * 60, false)]
    [InlineData(true, 9 * 60, 17 * 60, 8 * 60 + 59, false)]
    [InlineData(true, 12 * 60, 12 * 60, 12 * 60, false)]
    public void QuietHours_UsesLocalTimeAndTreatsAnEqualWindowAsEmpty(
        bool enabled,
        int start,
        int end,
        int now,
        bool quiet)
    {
        Assert.Equal(quiet, QuietHours.IsQuiet(enabled, start, end, TimeSpan.FromMinutes(now)));
    }

    [Fact]
    public void QuietHours_ParsesAClockTimeAndClampsStoredMinutes()
    {
        Assert.True(QuietHours.TryParse("22:00", out var start));
        Assert.Equal(22 * 60, start);
        Assert.True(QuietHours.TryParse("7:05", out var end));
        Assert.Equal((7 * 60) + 5, end);
        Assert.False(QuietHours.TryParse("24:00", out _));
        Assert.False(QuietHours.TryParse("22:60", out _));
        Assert.False(QuietHours.TryParse("2200", out _));
        Assert.Equal("07:05", QuietHours.Format((7 * 60) + 5));
        Assert.Equal(0, QuietHours.Normalize(-5));
        Assert.Equal((24 * 60) - 1, QuietHours.Normalize(9999));
        Assert.Equal(QuietHours.MenuCaption, QuietHours.Caption(false));
        Assert.Equal(QuietHours.EnabledCaption, QuietHours.Caption(true));
    }

    [Fact]
    public void UpdateCheck_DoesNotContactAServerUntilAFeedExists()
    {
        Assert.Equal(UpdateCheck.ItchFeed, string.Empty);
        Assert.False(UpdateCheck.ContactsNetwork);
        Assert.False(UpdateCheck.OffersStorePage);
        var message = UpdateCheck.Message(AppVersion.Display);
        Assert.Contains(AppVersion.Display, message, StringComparison.Ordinal);
        Assert.Contains("does not look", message, StringComparison.Ordinal);
        Assert.Contains("no Itch version feed", message, StringComparison.Ordinal);
        Assert.Contains("not the Microsoft Store build", message, StringComparison.Ordinal);
        Assert.Equal("ms-windows-store://downloadsandupdates", UpdateCheck.StoreUpdatesUri);

        var root = FindRepoRoot();
        var update = File.ReadAllText(Path.Combine(
            root, "src", "ActiveWallpaperAppForLivestreams", "Services", "UpdateCheck.cs"));
        Assert.DoesNotContain("HttpClient", update, StringComparison.Ordinal);
        Assert.DoesNotContain("WebRequest", update, StringComparison.Ordinal);

        var app = File.ReadAllText(Path.Combine(
            root, "src", "ActiveWallpaperAppForLivestreams", "App.xaml.cs"));
        var startupEnd = app.IndexOf("private void OnDisplaySettingsChanged", StringComparison.Ordinal);
        var startupAt = app.IndexOf("protected override async void OnStartup", StringComparison.Ordinal);
        Assert.True(startupAt >= 0 && startupEnd > startupAt);
        var startup = app[startupAt..startupEnd];
        Assert.Contains("UpdateCheckRequested", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("new UpdateCheckDialog", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("TryOpenStoreUpdates", startup, StringComparison.Ordinal);
        Assert.Equal(1, Count(app, "new UpdateCheckDialog"));
        Assert.Equal(1, Count(app, "OpenLiveNowCaption"));

        var rejectedAt = app.IndexOf("private void NoteRejectedSwitch", StringComparison.Ordinal);
        var rejectedEnd = app.IndexOf("private static string? PlaybackKind", StringComparison.Ordinal);
        Assert.True(rejectedAt >= 0 && rejectedEnd > rejectedAt);
        Assert.Contains("OpenLiveNowCaption", app[rejectedAt..rejectedEnd], StringComparison.Ordinal);
    }

    [Fact]
    public void QuietHoursNotice_AnnouncesAChangeAndMatchesWhatStaysPaused()
    {
        Assert.Equal(10_000, QuietHours.NoticeTimeoutMs);
        Assert.Equal(5_000, TrayIconService.InfoBalloonTimeoutMs);
        Assert.False(QuietHours.ShouldAnnounce(initialSample: true, changed: true));
        Assert.False(QuietHours.ShouldAnnounce(initialSample: false, changed: false));
        Assert.True(QuietHours.ShouldAnnounce(initialSample: false, changed: true));

        var started = QuietHours.NoticeBody(
            entering: true,
            endMinutes: 7 * 60,
            PlaybackHold.Kind.None,
            userPaused: false,
            noLiveStream: false);
        Assert.Equal("Quiet hours started. The wallpaper is paused until 07:00.", started);

        Assert.Equal(
            "Quiet hours ended. The wallpaper stays paused while the screen is locked.",
            QuietHours.NoticeBody(false, 7 * 60, PlaybackHold.Kind.Sleep, userPaused: false, noLiveStream: false));
        Assert.Equal(
            "Quiet hours ended. The wallpaper stays paused while a fullscreen app is in front.",
            QuietHours.NoticeBody(false, 7 * 60, PlaybackHold.Kind.Game, userPaused: true, noLiveStream: false));
        Assert.Equal(
            "Quiet hours ended. Your pause is still on.",
            QuietHours.NoticeBody(false, 7 * 60, PlaybackHold.Kind.None, userPaused: true, noLiveStream: false));
        Assert.Equal(
            "Quiet hours ended.",
            QuietHours.NoticeBody(false, 7 * 60, PlaybackHold.Kind.None, userPaused: false, noLiveStream: true));
        Assert.Equal(
            "Quiet hours ended. The wallpaper is playing again.",
            QuietHours.NoticeBody(false, 7 * 60, PlaybackHold.Kind.None, userPaused: false, noLiveStream: false));

        using var icon = new System.Windows.Forms.NotifyIcon();
        Assert.False(TrayBalloon.TryHide(icon));
    }

    [Fact]
    public void Brightness_StaysIndependentOfVolume()
    {
        Assert.Equal(0, WallpaperHost.ClampBrightness(-1));
        Assert.Equal(100, WallpaperHost.ClampBrightness(140));
        Assert.Equal("0.4", WallpaperHost.FormatBrightness(40));
        Assert.Equal("1", WallpaperHost.FormatBrightness(100));
        var script = WallpaperHost.BuildPlayerStateScript(muted: true, paused: true, volume: 80, brightness: 25);
        Assert.Contains("el.volume = 0", script, StringComparison.Ordinal);
        Assert.Contains("brightness(0.25)", script, StringComparison.Ordinal);
        Assert.DoesNotContain("el.volume = 0.25", script, StringComparison.Ordinal);
    }

    private static int Count(string text, string value)
    {
        var count = 0;
        var at = 0;
        while ((at = text.IndexOf(value, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += value.Length;
        }

        return count;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "VERSION")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find the repo root from " + AppContext.BaseDirectory);
    }
}
