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

    /// <summary>
    /// A Windows toast or balloon is about 396 DIPs wide in the notification corner.
    /// This is that width plus a small gap, so the cue sits just to the left of it.
    /// </summary>
    internal const double ToastClearanceDip = 396 + 16;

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
    /// Puts the cue beside the notification area, just left of the corner a toast occupies.
    /// A bottom or top taskbar keeps the tray at the right; a side taskbar keeps it at the bottom.
    /// The arrow sits on the side toward that corner and angles toward it.
    /// </summary>
    internal static Anchor Place(Rect bounds, Rect working, double width, double height, double margin)
    {
        var edge = EdgeFrom(bounds, working);
        var leftOfToast = LeftOfToast(working, width, margin);
        return edge switch
        {
            TaskbarEdge.Top => new Anchor(leftOfToast, working.Top + margin, edge),
            TaskbarEdge.Left => new Anchor(working.Left + margin, working.Bottom - height - margin, edge),
            TaskbarEdge.Right => new Anchor(leftOfToast, working.Bottom - height - margin, edge),
            _ => new Anchor(leftOfToast, working.Bottom - height - margin, TaskbarEdge.Bottom)
        };
    }

    /// <summary>
    /// Right-aligned cues move left by <see cref="ToastClearanceDip"/>. A narrow screen keeps the cue on the desktop.
    /// </summary>
    internal static double LeftOfToast(Rect working, double width, double margin)
    {
        var left = working.Right - width - margin - ToastClearanceDip;
        var min = working.Left + margin;
        return left < min ? min : left;
    }

    internal static Rect ToDips(System.Drawing.Rectangle pixels, double scale)
    {
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
        {
            scale = 1;
        }

        return new Rect(pixels.X / scale, pixels.Y / scale, pixels.Width / scale, pixels.Height / scale);
    }

    /// <summary>How far the arrow turns off its straight edge so it aims at the tray corner.</summary>
    internal const double ArrowAngleDegrees = 45;

    internal const double ArrowNudgeDip = 6;

    /// <summary>
    /// Glyph, clockwise rotation, whether it sits to the right of the message, and the nudge toward the tray.
    /// The cue is left of a corner toast, so a bottom-taskbar triangle points down-right instead of straight down.
    /// </summary>
    internal readonly record struct ArrowHint(string Glyph, double AngleDegrees, bool OnRight, double NudgeX, double NudgeY);

    internal static ArrowHint ArrowFor(TaskbarEdge edge) => edge switch
    {
        TaskbarEdge.Top => new("\u25B2", ArrowAngleDegrees, true, ArrowNudgeDip, -ArrowNudgeDip),
        TaskbarEdge.Left => new("\u25C0", -ArrowAngleDegrees, false, -ArrowNudgeDip, ArrowNudgeDip),
        TaskbarEdge.Right => new("\u25B6", ArrowAngleDegrees, true, ArrowNudgeDip, ArrowNudgeDip),
        _ => new("\u25BC", -ArrowAngleDegrees, true, ArrowNudgeDip, ArrowNudgeDip)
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
