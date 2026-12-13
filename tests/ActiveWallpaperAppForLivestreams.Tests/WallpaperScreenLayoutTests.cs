using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WallpaperScreenLayoutTests
{
    private static WallpaperScreen Screen(string name, int left, int top, int width, int height, bool primary) =>
        new(name, left, top, width, height, primary);

    [Fact]
    public void PerScreenWindows_AreUsedOnlyWhenSelectedScalesDiffer()
    {
        Assert.False(WallpaperScreenLayout.UsePerScreenWindows(1, [1.5]));
        Assert.False(WallpaperScreenLayout.UsePerScreenWindows(2, [1.0, 1.0]));
        Assert.False(WallpaperScreenLayout.UsePerScreenWindows(2, [1.25, 1.255]));
        Assert.True(WallpaperScreenLayout.UsePerScreenWindows(2, [1.0, 1.5]));
        Assert.True(WallpaperScreenLayout.ScalesDiffer([1.0, 2.0]));
        Assert.False(WallpaperScreenLayout.ScalesDiffer([1.25]));
    }

    [Fact]
    public void SliceForScreen_ShiftsTheSpanningPictureToThatScreen()
    {
        var screens = new[]
        {
            Screen(@"\\.\DISPLAY1", 0, 0, 1920, 1080, primary: true),
            Screen(@"\\.\DISPLAY2", 1920, 0, 1280, 1024, primary: false)
        };
        var union = WallpaperScreens.Union(screens);
        var first = WallpaperScreenLayout.SliceForScreen(union, screens[0], 1.0);
        Assert.Equal(union.Width, first.ViewWidth, 3);
        Assert.Equal(union.Height, first.ViewHeight, 3);
        Assert.Equal(0, first.OffsetX, 3);
        Assert.Equal(0, first.OffsetY, 3);
        Assert.Equal(1, first.LetterboxScale, 3);

        var second = WallpaperScreenLayout.SliceForScreen(union, screens[1], 1.5);
        Assert.Equal(union.Width / 1.5, second.ViewWidth, 3);
        Assert.Equal(union.Height / 1.5, second.ViewHeight, 3);
        Assert.Equal(-1920 / 1.5, second.OffsetX, 3);
        Assert.Equal(0, second.OffsetY, 3);
    }

    [Fact]
    public void Letterbox_CentersContentAndKeepsItsAspect()
    {
        var fit = WallpaperScreenLayout.Letterbox(200, 100, 200, 200);
        Assert.Equal(1, fit.Scale, 3);
        Assert.Equal(0, fit.Left, 3);
        Assert.Equal(50, fit.Top, 3);

        var wide = WallpaperScreenLayout.Letterbox(400, 100, 200, 200);
        Assert.Equal(0.5, wide.Scale, 3);
        Assert.Equal(0, wide.Left, 3);
        Assert.Equal(75, wide.Top, 3);
    }

    [Fact]
    public void OwnerScreen_PrefersThePrimary_AndFolderNamesStaySafe()
    {
        var screens = new[]
        {
            Screen(@"\\.\DISPLAY2", 1920, 0, 1280, 1024, primary: false),
            Screen(@"\\.\DISPLAY1", 0, 0, 1920, 1080, primary: true)
        };
        Assert.Equal(@"\\.\DISPLAY1", WallpaperScreenLayout.OwnerScreen(screens).DeviceName);
        Assert.Equal("DISPLAY2", WallpaperScreenLayout.ScreenFolderSuffix(@"\\.\DISPLAY2"));
        Assert.Equal("screen", WallpaperScreenLayout.ScreenFolderSuffix("\\"));
        Assert.EndsWith("WebView2ScreenDISPLAY2", WallpaperScreenLayout.SliceUserDataFolder(@"\\.\DISPLAY2"), StringComparison.Ordinal);
    }
}
