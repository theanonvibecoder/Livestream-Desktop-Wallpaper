using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class RecordingTransportTests
{
    [Fact]
    public void FormatReadout_UsesThePlayerClock()
    {
        Assert.Equal("12:40 of 48:00", RecordingTransport.FormatReadout(760, 2880));
        Assert.Equal("0:00 of 1:01:01", RecordingTransport.FormatReadout(0, 3661));
        Assert.Equal("— of —", RecordingTransport.FormatReadout(null, null));
        Assert.Equal("—", RecordingTransport.FormatClock(double.PositiveInfinity));
        Assert.Equal("1:00:00", RecordingTransport.FormatClock(3600));
    }

    [Fact]
    public void Jumps_StayInsideTheRecording()
    {
        Assert.Equal(85, RecordingTransport.JumpBy(100, -RecordingTransport.ShortJumpSeconds, 2880));
        Assert.Equal(0, RecordingTransport.JumpBy(10, -RecordingTransport.LongJumpSeconds, 2880));
        Assert.Equal(2880, RecordingTransport.JumpBy(2870, RecordingTransport.LongJumpSeconds, 2880));
        Assert.Equal(0, RecordingTransport.ClampSeconds(double.NaN, 2880));
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("  ", true, true)]
    [InlineData("dustups-texas", true, false)]
    [InlineData(null, false, false)]
    public void OffersTimeline_RequiresAKnownRecordingThatIsNotACatalogLivestream(
        string? selectedStreamId,
        bool knownRecording,
        bool expected)
    {
        Assert.Equal(expected, RecordingTransport.OffersTimeline(selectedStreamId, knownRecording));
    }

    [Theory]
    [InlineData(false, null, true, true)]
    [InlineData(false, "  ", true, true)]
    [InlineData(false, "dustups-texas", true, false)]
    [InlineData(false, null, false, false)]
    [InlineData(true, null, true, false)]
    [InlineData(true, "dustups-texas", false, false)]
    public void ShowTransportMenu_OnlyForAPlayingRecording(
        bool noLiveStream,
        string? selectedStreamId,
        bool knownRecording,
        bool expected)
    {
        Assert.Equal(
            expected,
            RecordingTransport.ShowTransportMenu(noLiveStream, selectedStreamId, knownRecording));
    }

    [Fact]
    public void Create_DisablesTheTimelineUntilARecordingHasADuration()
    {
        var idle = RecordingTransport.Create(null, paused: false, available: false, default);
        Assert.False(idle.CanPause);
        Assert.False(idle.CanSeek);
        Assert.Equal("— of —", idle.Readout);
        Assert.Equal("No pre-recorded video is playing", idle.Heading);

        var waiting = RecordingTransport.Create(
            "Nest cam",
            paused: true,
            available: true,
            RecordingTransport.PlaybackSample.Missing);
        Assert.True(waiting.CanPause);
        Assert.False(waiting.CanSeek);
        Assert.Equal("Resume", waiting.PauseLabel);
        Assert.Equal("Waiting for the video timeline.", waiting.Hint);

        var ready = RecordingTransport.Create(
            "Nest cam",
            paused: false,
            available: true,
            new RecordingTransport.PlaybackSample(760, 2880));
        Assert.True(ready.CanSeek);
        Assert.Equal("Pause", ready.PauseLabel);
        Assert.Equal("12:40 of 48:00", ready.Readout);
        Assert.Equal(760, ready.SliderValue);
        Assert.Equal(2880, ready.SliderMaximum);
    }

    [Fact]
    public void ParseSample_ReadsFiniteTimesAndDropsALivestreamDuration()
    {
        var sample = RecordingTransport.ParseSample("{\"current\":12.5,\"duration\":48}");
        Assert.Equal(12.5, sample.CurrentSeconds);
        Assert.Equal(48, sample.DurationSeconds);

        var live = RecordingTransport.ParseSample("{\"current\":3,\"duration\":1e20}");
        Assert.Equal(3, live.CurrentSeconds);
        Assert.Null(live.DurationSeconds);
        Assert.False(RecordingTransport.HasFiniteDuration(live.DurationSeconds));

        Assert.Equal(RecordingTransport.PlaybackSample.Missing, RecordingTransport.ParseSample(null));
        Assert.Equal(RecordingTransport.PlaybackSample.Missing, RecordingTransport.ParseSample("null"));
        Assert.Equal(RecordingTransport.PlaybackSample.Missing, RecordingTransport.ParseSample("not json"));
    }

    [Fact]
    public void SeekScript_MovesTheEmbedAndKeepsAPausedRecordingPaused()
    {
        var playing = WallpaperHost.BuildSeekScript(12.5, remainPaused: false);
        Assert.NotNull(playing);
        Assert.Contains("func:'seekTo'", playing, StringComparison.Ordinal);
        Assert.Contains("wallpaper-seek", playing, StringComparison.Ordinal);
        Assert.Contains("var seconds = 12.5;", playing, StringComparison.Ordinal);
        Assert.DoesNotContain("pauseVideo", playing, StringComparison.Ordinal);
        Assert.DoesNotContain("playVideo", playing, StringComparison.Ordinal);

        var paused = WallpaperHost.BuildSeekScript(0, remainPaused: true);
        Assert.NotNull(paused);
        Assert.Contains("pauseVideo", paused, StringComparison.Ordinal);
        Assert.Contains("var seconds = 0;", paused, StringComparison.Ordinal);
        Assert.Null(WallpaperHost.BuildSeekScript(double.NaN, remainPaused: false));
        Assert.Null(WallpaperHost.BuildSeekScript(-1, remainPaused: false));
    }

    [Fact]
    public void PlayerShell_StoresTheFrameClockWithoutWebMessages()
    {
        Assert.Equal(172800, RecordingTransport.MaxDurationSeconds);
        Assert.Contains("wallpaper-position", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("__wallpaperPosition", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("172800", WallpaperHost.PlayerShellDocument, StringComparison.Ordinal);
        Assert.Contains("__wallpaperPosition", WallpaperHost.PositionReadScript, StringComparison.Ordinal);

        var keepAlive = WallpaperHost.BuildPlayerKeepAliveScript();
        Assert.Contains("wallpaper-position", keepAlive, StringComparison.Ordinal);
        Assert.Contains("wallpaper-seek", keepAlive, StringComparison.Ordinal);
        Assert.Contains("currentTime", keepAlive, StringComparison.Ordinal);
        Assert.Contains("https://wallpaper.invalid", keepAlive, StringComparison.Ordinal);
        Assert.DoesNotContain("playVideo", keepAlive, StringComparison.Ordinal);
    }

    [Fact]
    public void BottomRight_SitsFlushWithTheUsableDesktop()
    {
        var corner = RecordingTransport.BottomRight(0, 0, 1920, 1040, 520, 80);
        Assert.Equal(1400, corner.Left);
        Assert.Equal(960, corner.Top);

        var taskbarOnTop = RecordingTransport.BottomRight(0, 48, 1920, 1080, 520, 80);
        Assert.Equal(1400, taskbarOnTop.Left);
        Assert.Equal(1000, taskbarOnTop.Top);

        var taskbarOnLeft = RecordingTransport.BottomRight(62, 0, 1920, 1040, 520, 80);
        Assert.Equal(1400, taskbarOnLeft.Left);
        Assert.Equal(960, taskbarOnLeft.Top);

        var tooBig = RecordingTransport.BottomRight(10, 20, 400, 300, 900, 800);
        Assert.Equal(10, tooBig.Left);
        Assert.Equal(20, tooBig.Top);

        var unknown = RecordingTransport.BottomRight(0, 40, 800, 600, double.NaN, -5);
        Assert.Equal(800, unknown.Left);
        Assert.Equal(600, unknown.Top);
    }

    [Fact]
    public void TransportWindow_IsAThinTimeline()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            RecordingTransportWindow? window = null;
            try
            {
                if (Application.Current is null)
                {
                    var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    application.Resources["DialogWindow"] = new Style(typeof(Window));
                }

                window = new RecordingTransportWindow();
                window.Opacity = 0;
                window.ShowInTaskbar = false;
                window.Show();
                window.UpdateLayout();

                var area = SystemParameters.WorkArea;
                var corner = RecordingTransport.BottomRight(
                    area.Left,
                    area.Top,
                    area.Right,
                    area.Bottom,
                    window.ActualWidth,
                    window.ActualHeight);
                Assert.Equal(corner.Left, window.Left, precision: 0);
                Assert.Equal(corner.Top, window.Top, precision: 0);

                Assert.InRange(window.ActualHeight, 48, 190);
                var slider = FindDescendant<System.Windows.Controls.Slider>(window);
                Assert.NotNull(slider);
                Assert.True(slider!.ActualWidth > window.ActualWidth - 36, $"slider {slider.ActualWidth} window {window.ActualWidth} height {window.ActualHeight}");

                var buttons = FindDescendants<System.Windows.Controls.Button>(window);
                Assert.Equal(8, buttons.Count);
                Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "Previous recording");
                Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "Next recording");
                Assert.Contains(
                    FindDescendants<System.Windows.Controls.TextBlock>(window),
                    block => AutomationProperties.GetName(block) == "Recording title");
                var readout = FindDescendants<System.Windows.Controls.TextBlock>(window)
                    .Single(block => AutomationProperties.GetName(block) == "Playback time");
                var used = buttons.Sum(button => button.ActualWidth + button.Margin.Left + button.Margin.Right)
                    + readout.ActualWidth
                    + 20;
                Assert.True(used <= window.ActualWidth, $"controls {used} window {window.ActualWidth}");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }

    [Fact]
    public void NeighborRecording_MovesWithinTheDustupsRanchList()
    {
        var first = Recording("aaaaaaaaaaa", "First ranch stream");
        var second = Recording("bbbbbbbbbbb", "Second ranch stream");
        var other = Recording("ccccccccccc", "Other channel");
        other.ChannelId = "UCotherchannel000000000";
        var list = new[] { first, second };

        Assert.Equal(second.Id, RecordingTransport.NeighborRecording(list, first.Url, 1)!.Id);
        Assert.Equal(first.Id, RecordingTransport.NeighborRecording(list, second.Url, -1)!.Id);
        Assert.Null(RecordingTransport.NeighborRecording(list, first.Url, -1));
        Assert.Null(RecordingTransport.NeighborRecording(list, second.Url, 1));
        Assert.Null(RecordingTransport.NeighborRecording([other], other.Url, 1));
    }

    [Fact]
    public void CatalogChecks_PauseWhileLockedOrFullscreen()
    {
        Assert.True(CatalogAvailability.ShouldPauseCatalogChecks(sessionLocked: true, fullscreenInFront: false));
        Assert.True(CatalogAvailability.ShouldPauseCatalogChecks(sessionLocked: false, fullscreenInFront: true));
        Assert.False(CatalogAvailability.ShouldPauseCatalogChecks(sessionLocked: false, fullscreenInFront: false));
    }

    private static ActiveWallpaperAppForLivestreams.Models.CatalogStream Recording(string videoId, string title) => new()
    {
        Id = RecordedBroadcasts.IdPrefix + videoId,
        Name = title,
        Url = RecordedBroadcasts.WatchUrl(videoId),
        ChannelId = RecordedBroadcasts.DustupsRanchChannelId
    };

    private static T? FindDescendant<T>(DependencyObject root)
        where T : DependencyObject
        => FindDescendants<T>(root).FirstOrDefault();

    private static List<T> FindDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(FindDescendants<T>(child));
        }

        return found;
    }
}
