namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Layout for drawing each selected screen at that screen's own scale.
/// One spanning window is kept when every selected screen uses the same scale.
/// </summary>
internal static class WallpaperScreenLayout
{
    internal readonly record struct SliceLayout(
        double ViewWidth,
        double ViewHeight,
        double OffsetX,
        double OffsetY,
        double LetterboxScale,
        double LetterboxLeft,
        double LetterboxTop);

    internal static bool ScalesDiffer(IReadOnlyList<double> scales)
    {
        if (scales.Count < 2)
        {
            return false;
        }

        var first = scales[0];
        foreach (var scale in scales)
        {
            if (Math.Abs(scale - first) > 0.01)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Separate screen windows are used when selected screens do not share one scale.
    /// </summary>
    internal static bool UsePerScreenWindows(int screenCount, IReadOnlyList<double> scales) =>
        screenCount > 1 && ScalesDiffer(scales);

    internal static WallpaperScreen OwnerScreen(IReadOnlyList<WallpaperScreen> screens)
    {
        foreach (var screen in screens)
        {
            if (screen.Primary)
            {
                return screen;
            }
        }

        return screens[0];
    }

    /// <summary>
    /// The spanning picture, sized for this screen's scale, shifted so this screen shows its own slice.
    /// </summary>
    internal static SliceLayout SliceForScreen(
        WallpaperScreens.Span union,
        WallpaperScreen screen,
        double screenScale)
    {
        var scale = screenScale > 0 && !double.IsNaN(screenScale) && !double.IsInfinity(screenScale)
            ? screenScale
            : 1;
        var viewWidth = union.Width / scale;
        var viewHeight = union.Height / scale;
        var offsetX = -(screen.Left - union.Left) / scale;
        var offsetY = -(screen.Top - union.Top) / scale;
        var sliceWidth = screen.Width / scale;
        var sliceHeight = screen.Height / scale;
        var fit = Letterbox(sliceWidth, sliceHeight, sliceWidth, sliceHeight);
        return new SliceLayout(
            viewWidth,
            viewHeight,
            offsetX,
            offsetY,
            fit.Scale,
            fit.Left,
            fit.Top);
    }

    /// <summary>Fit content inside a box and center it, leaving bars when the aspect differs.</summary>
    internal static (double Scale, double Left, double Top) Letterbox(
        double contentWidth,
        double contentHeight,
        double boxWidth,
        double boxHeight)
    {
        if (contentWidth <= 0 || contentHeight <= 0 || boxWidth <= 0 || boxHeight <= 0)
        {
            return (1, 0, 0);
        }

        var scale = Math.Min(boxWidth / contentWidth, boxHeight / contentHeight);
        var left = (boxWidth - contentWidth * scale) / 2;
        var top = (boxHeight - contentHeight * scale) / 2;
        return (scale, left, top);
    }

    internal static string ScreenFolderSuffix(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return "screen";
        }

        var chars = deviceName.Where(char.IsLetterOrDigit).ToArray();
        return chars.Length == 0 ? "screen" : new string(chars);
    }

    internal static string SliceUserDataFolder(string deviceName) =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            "WebView2Screen" + ScreenFolderSuffix(deviceName));
}
