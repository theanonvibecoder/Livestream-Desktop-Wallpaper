using System.Windows;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A short, non-modal cue that points at the system tray. The window stays in one corner
/// and closes on click or when <see cref="Duration"/> elapses.
/// </summary>
internal static class TrayPointerCue
{
    internal static readonly TimeSpan Duration = TimeSpan.FromSeconds(6);

    internal const double WidthDip = 300;
    internal const double HeightDip = 92;
    internal const double MarginDip = 12;

    internal enum TaskbarEdge
    {
        Bottom,
        Top,
        Left,
        Right
    }

    internal readonly record struct Anchor(double Left, double Top, TaskbarEdge Edge);

    internal readonly record struct Palette(
        System.Windows.Media.Color Background,
        System.Windows.Media.Color Foreground,
        System.Windows.Media.Color Accent,
        bool Animate);

    internal static bool DurationIsShortAttention =>
        Duration >= TimeSpan.FromSeconds(2) && Duration <= TimeSpan.FromSeconds(10);

    internal static TaskbarEdge EdgeFrom(Rect bounds, Rect working)
    {
        const double tolerance = 1;
        if (working.Top > bounds.Top + tolerance)
        {
            return TaskbarEdge.Top;
        }

        if (working.Left > bounds.Left + tolerance)
        {
            return TaskbarEdge.Left;
        }

        if (working.Right < bounds.Right - tolerance)
        {
            return TaskbarEdge.Right;
        }

        return TaskbarEdge.Bottom;
    }

    /// <summary>
    /// Puts the cue in the working-area corner nearest the notification area.
    /// A bottom or top taskbar keeps the tray at the right; a side taskbar keeps it at the bottom.
    /// </summary>
    internal static Anchor Place(Rect bounds, Rect working, double width, double height, double margin)
    {
        var edge = EdgeFrom(bounds, working);
        return edge switch
        {
            TaskbarEdge.Top => new Anchor(working.Right - width - margin, working.Top + margin, edge),
            TaskbarEdge.Left => new Anchor(working.Left + margin, working.Bottom - height - margin, edge),
            TaskbarEdge.Right => new Anchor(working.Right - width - margin, working.Bottom - height - margin, edge),
            _ => new Anchor(working.Right - width - margin, working.Bottom - height - margin, TaskbarEdge.Bottom)
        };
    }

    internal static Rect ToDips(System.Drawing.Rectangle pixels, double scale)
    {
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
        {
            scale = 1;
        }

        return new Rect(pixels.X / scale, pixels.Y / scale, pixels.Width / scale, pixels.Height / scale);
    }

    internal static string ArrowGlyph(TaskbarEdge edge) => edge switch
    {
        TaskbarEdge.Top => "\u25B2",
        TaskbarEdge.Left => "\u25C0",
        TaskbarEdge.Right => "\u25B6",
        _ => "\u25BC"
    };

    /// <summary>
    /// High Contrast keeps the system window colors. Light and dark use opaque greens that stay
    /// readable on white and on near-black. A missing theme choice uses the light pair.
    /// </summary>
    internal static Palette ChoosePalette(bool highContrast, bool? appsUseLightTheme, bool animationsEnabled)
    {
        if (highContrast)
        {
            return new Palette(
                System.Windows.SystemColors.WindowColor,
                System.Windows.SystemColors.WindowTextColor,
                System.Windows.SystemColors.HighlightColor,
                animationsEnabled);
        }

        var light = appsUseLightTheme ?? true;
        return light
            ? new Palette(System.Windows.Media.Color.FromRgb(255, 255, 255), System.Windows.Media.Color.FromRgb(20, 20, 20), System.Windows.Media.Color.FromRgb(0, 99, 47), animationsEnabled)
            : new Palette(System.Windows.Media.Color.FromRgb(32, 32, 32), System.Windows.Media.Color.FromRgb(255, 255, 255), System.Windows.Media.Color.FromRgb(126, 231, 160), animationsEnabled);
    }

    internal static bool? ReadAppsUseLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") switch
            {
                int value => value != 0,
                _ => null
            };
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the app theme: {ex.Message}");
            return null;
        }
    }
}
