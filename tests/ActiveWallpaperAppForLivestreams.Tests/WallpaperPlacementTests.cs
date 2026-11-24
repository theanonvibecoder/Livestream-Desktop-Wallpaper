using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WallpaperPlacementTests
{
    [Fact]
    public void ChildClickThroughRefresh_IsMuchFasterThanTheAttachHealthTick()
    {
        Assert.True(DesktopWallpaper.ChildClickThroughRefreshInterval <= TimeSpan.FromMilliseconds(500));
        Assert.True(DesktopWallpaper.ChildClickThroughRefreshInterval > TimeSpan.Zero);
    }

    [Fact]
    public void WallpaperPixelOrigin_AttachedUsesVirtualOffset()
    {
        var origin = DesktopWallpaper.WallpaperPixelOrigin(
            boundsLeft: 0,
            boundsTop: 0,
            virtualLeft: -1920,
            virtualTop: -1080,
            attached: true);

        Assert.Equal(1920, origin.X);
        Assert.Equal(1080, origin.Y);
    }

    [Fact]
    public void IsHostedBy_AcceptsTheAncestorWhenGetParentStaysNull()
    {
        var worker = new IntPtr(0x504D0);
        Assert.True(DesktopWallpaper.IsHostedBy(worker, getParentResult: IntPtr.Zero, getAncestorResult: worker));
        Assert.True(DesktopWallpaper.IsHostedBy(worker, getParentResult: worker, getAncestorResult: worker));
        Assert.False(DesktopWallpaper.IsHostedBy(worker, IntPtr.Zero, new IntPtr(0x1000C)));
        Assert.False(DesktopWallpaper.IsHostedBy(IntPtr.Zero, worker, worker));
    }

    [Fact]
    public void NeedsWorkerSpawn_SkipsTheSpawnWhenProgmanAlreadyHasAWallpaperWorker()
    {
        Assert.False(DesktopWallpaper.NeedsWorkerSpawn(foundTopLevelSibling: false, foundProgmanChild: true));
        Assert.False(DesktopWallpaper.NeedsWorkerSpawn(foundTopLevelSibling: true, foundProgmanChild: false));
        Assert.True(DesktopWallpaper.NeedsWorkerSpawn(foundTopLevelSibling: false, foundProgmanChild: false));
    }

    [Fact]
    public void WallpaperPixelOrigin_TopLevelUsesScreenCoordinates()
    {
        var origin = DesktopWallpaper.WallpaperPixelOrigin(0, 0, -1920, 0, attached: false);

        Assert.Equal(0, origin.X);
        Assert.Equal(0, origin.Y);
    }

    [Theory]
    [InlineData(1920, 96u, 1920)]
    [InlineData(1920, 144u, 1280)]
    [InlineData(1500, 120u, 1200)]
    public void DipsFromPhysical_UsesTargetMonitorDpi(int pixels, uint dpi, double expected)
    {
        var dips = DesktopWallpaper.DipsFromPhysical(pixels, DesktopWallpaper.ScaleFromDpi(dpi));
        Assert.Equal(expected, dips, 3);
    }

    [Theory]
    [InlineData(0u, 1)]
    [InlineData(95u, 1)]
    [InlineData(96u, 1)]
    [InlineData(192u, 2)]
    public void ScaleFromDpi_RejectsBogusValues(uint dpi, double expected)
    {
        Assert.Equal(expected, DesktopWallpaper.ScaleFromDpi(dpi));
    }
}
