using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class ForegroundDemandTests
{
    private static readonly ForegroundDemand.PixelRect Monitor = new(0, 0, 1920, 1080);
    private static readonly ForegroundDemand.PixelRect WorkArea = new(0, 0, 1920, 1040);

    [Fact]
    public void CoversMonitor_RejectsAMaximizedWorkAreaWindow()
    {
        Assert.True(ForegroundDemand.CoversMonitor(Monitor, Monitor));
        Assert.True(ForegroundDemand.CoversMonitor(new( -1, -1, 1921, 1081), Monitor));
        Assert.False(ForegroundDemand.CoversMonitor(WorkArea, Monitor));
        Assert.False(ForegroundDemand.CoversMonitor(new(0, 0, 1910, 1080), Monitor));
    }

    [Fact]
    public void IsHighDemand_MatchesExclusiveAndBorderlessButNotCaptionedMaximize()
    {
        Assert.False(ForegroundDemand.IsHighDemand(Window()));
        Assert.True(ForegroundDemand.IsHighDemand(Window(exclusive: true)));
        Assert.True(ForegroundDemand.IsHighDemand(Window(covers: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(covers: true, captionedMaximize: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(covers: false, captionedMaximize: true)));
        Assert.True(ForegroundDemand.IsHighDemand(Window(covers: true, presentation: true, captionedMaximize: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(presentation: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(covers: true, ownProcess: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(covers: true, shell: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(covers: true, cloaked: true)));
        Assert.False(ForegroundDemand.IsHighDemand(Window(exists: false, exclusive: false)));
        Assert.True(ForegroundDemand.IsHighDemand(Window(exists: false, exclusive: true)));
    }

    [Fact]
    public void HoldAfterSample_WaitsForTwoAgreeingSamples()
    {
        var streak = 0;
        var held = false;
        streak = ForegroundDemand.NextStreak(streak, demanding: true);
        held = ForegroundDemand.HoldAfterSample(held, streak);
        Assert.False(held);
        streak = ForegroundDemand.NextStreak(streak, demanding: true);
        held = ForegroundDemand.HoldAfterSample(held, streak);
        Assert.True(held);

        streak = ForegroundDemand.NextStreak(streak, demanding: false);
        held = ForegroundDemand.HoldAfterSample(held, streak);
        Assert.True(held);
        streak = ForegroundDemand.NextStreak(streak, demanding: false);
        held = ForegroundDemand.HoldAfterSample(held, streak);
        Assert.False(held);
    }

    [Fact]
    public void Sample_DoesNotThrow()
    {
        var window = ForegroundDemand.Sample();
        _ = ForegroundDemand.IsHighDemand(window);
        Assert.Equal(TimeSpan.FromSeconds(1), ForegroundDemand.PollInterval);
    }

    private static ForegroundDemand.Window Window(
        bool exists = true,
        bool ownProcess = false,
        bool shell = false,
        bool cloaked = false,
        bool covers = false,
        bool captionedMaximize = false,
        bool exclusive = false,
        bool presentation = false) =>
        new(exists, ownProcess, shell, cloaked, covers, captionedMaximize, exclusive, presentation);
}
