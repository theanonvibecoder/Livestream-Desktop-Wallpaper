namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Restores the live chat window size and position. Chat visibility is not stored.
/// </summary>
internal static class LiveChatPlacement
{
    internal const double MinWidth = 280;
    internal const double MinHeight = 320;

    internal static bool TryRestore(
        double? left,
        double? top,
        double? width,
        double? height,
        double screenLeft,
        double screenTop,
        double screenWidth,
        double screenHeight,
        out double restoredLeft,
        out double restoredTop,
        out double restoredWidth,
        out double restoredHeight)
    {
        restoredLeft = 0;
        restoredTop = 0;
        restoredWidth = 0;
        restoredHeight = 0;
        if (left is not double savedLeft
            || top is not double savedTop
            || width is not double savedWidth
            || height is not double savedHeight
            || !double.IsFinite(savedLeft)
            || !double.IsFinite(savedTop)
            || !double.IsFinite(savedWidth)
            || !double.IsFinite(savedHeight)
            || screenWidth <= 0
            || screenHeight <= 0)
        {
            return false;
        }

        restoredWidth = Math.Clamp(savedWidth, MinWidth, Math.Max(MinWidth, screenWidth));
        restoredHeight = Math.Clamp(savedHeight, MinHeight, Math.Max(MinHeight, screenHeight));
        restoredLeft = savedLeft;
        restoredTop = savedTop;

        var screenRight = screenLeft + screenWidth;
        var screenBottom = screenTop + screenHeight;
        if (restoredLeft + restoredWidth < screenLeft + 40
            || restoredTop + 40 < screenTop
            || restoredLeft > screenRight - 40
            || restoredTop > screenBottom - 40)
        {
            return false;
        }

        restoredLeft = Math.Clamp(restoredLeft, screenLeft, Math.Max(screenLeft, screenRight - restoredWidth));
        restoredTop = Math.Clamp(restoredTop, screenTop, Math.Max(screenTop, screenBottom - restoredHeight));
        return true;
    }

    internal static bool IsUsable(double left, double top, double width, double height) =>
        double.IsFinite(left)
        && double.IsFinite(top)
        && double.IsFinite(width)
        && double.IsFinite(height)
        && width >= MinWidth
        && height >= MinHeight;
}
