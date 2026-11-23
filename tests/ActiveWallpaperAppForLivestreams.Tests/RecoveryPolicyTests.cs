using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class RecoveryPolicyTests
{
    [Fact]
    public void ShouldSpawnWorkerW_WaitsTwoMinutesBetweenSpawns()
    {
        var first = new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc);

        Assert.True(DesktopWallpaper.ShouldSpawnWorkerW(DateTime.MinValue, first));
        Assert.False(DesktopWallpaper.ShouldSpawnWorkerW(first, first.AddSeconds(30)));
        Assert.False(DesktopWallpaper.ShouldSpawnWorkerW(first, first.AddMinutes(2) - TimeSpan.FromSeconds(1)));
        Assert.True(DesktopWallpaper.ShouldSpawnWorkerW(first, first.AddMinutes(2)));
        Assert.True(DesktopWallpaper.ShouldSpawnWorkerW(first.AddMinutes(5), first));
        Assert.Equal(TimeSpan.FromMinutes(2), DesktopWallpaper.WorkerSpawnMinimumInterval);

        var shellA = new IntPtr(0x1000);
        var shellB = new IntPtr(0x2000);
        Assert.False(DesktopWallpaper.ShouldSpawnWorkerW(first, first.AddSeconds(30), shellA, shellA));
        Assert.True(DesktopWallpaper.ShouldSpawnWorkerW(first, first.AddSeconds(30), shellA, shellB));
    }

    [Fact]
    public void ProcessFailureCap_SurvivesAShortSuccessfulLoad()
    {
        Assert.True(WallpaperHost.ProcessFailureStabilityWindow >= TimeSpan.FromSeconds(30));
    }
}
