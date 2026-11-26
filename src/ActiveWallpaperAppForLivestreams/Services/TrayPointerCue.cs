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

    /// <summary>
    /// One text row with Close on the right. The old height stacked Close underneath.
    /// </summary>
    internal const double HeightDip = 56;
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
    /// A drawn arrow sits in the cue corner nearest the tray and points toward it.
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

    /// <summary>Drawn size of the arrow. The tip reaches the far corner of this box.</summary>
    internal const double ArrowSizeDip = 26;

    /// <summary>Stroke width of the shaft and head. A line, not a filled triangle.</summary>
    internal const double ArrowStrokeDip = 3.25;

    /// <summary>Gap between the arrow's box and the notification's inner corner.</summary>
    internal const double ArrowCornerInsetDip = 1;

    internal const double ArrowNudgeDip = 6;

    internal const string SoutheastArrowGlyph = "\u2198";

    internal const string NortheastArrowGlyph = "\u2197";

    internal const string SouthwestArrowGlyph = "\u2199";

    /// <summary>Tail, curve controls, tip, and the two barbs of the southeast arrow, in a <see cref="ArrowSizeDip"/> box.</summary>
    internal static readonly System.Windows.Point ArrowTail = new(4, 6.5);

    internal static readonly System.Windows.Point ArrowTip = new(ArrowSizeDip - (ArrowStrokeDip / 2), ArrowSizeDip - (ArrowStrokeDip / 2));

    /// <summary>Pulls the shaft off the diagonal as it leaves the tail. The tray is only roughly that way.</summary>
    internal static readonly System.Windows.Point ArrowCurveOut = new(16.5, 5);

    /// <summary>Brings the shaft back onto the diagonal so the head still points at the corner.</summary>
    internal static readonly System.Windows.Point ArrowCurveIn = new(ArrowTip.X - 7, ArrowTip.Y - 7);

    internal static readonly System.Windows.Point ArrowHeadAcross = new(ArrowTip.X - 9.5, ArrowTip.Y);

    internal static readonly System.Windows.Point ArrowHeadBack = new(ArrowTip.X, ArrowTip.Y - 9.5);

    /// <summary>
    /// Which emoji arrow, the clockwise turn from the drawn southeast arrow, which corner of the cue holds it,
    /// and the nudge toward the tray. The drawn figure is already ↘, so the usual bottom taskbar uses no extra turn.
    /// </summary>
    internal readonly record struct ArrowHint(
        string Glyph,
        double AngleDegrees,
        bool OnRight,
        bool AlongBottom,
        double NudgeX,
        double NudgeY);

    internal static ArrowHint ArrowFor(TaskbarEdge edge) => edge switch
    {
        TaskbarEdge.Top => new(NortheastArrowGlyph, -90, true, false, ArrowNudgeDip, -ArrowNudgeDip),
        TaskbarEdge.Left => new(SouthwestArrowGlyph, 90, false, true, -ArrowNudgeDip, ArrowNudgeDip),
        TaskbarEdge.Right => new(SoutheastArrowGlyph, 0, true, true, ArrowNudgeDip, ArrowNudgeDip),
        _ => new(SoutheastArrowGlyph, 0, true, true, ArrowNudgeDip, ArrowNudgeDip)
    };

    /// <summary>
    /// Open stroke of a southeast arrow: a curved shaft and two barbs. The bow is soft because the
    /// tray only sits roughly beyond the corner. Nothing is filled, so it stays a line at any scale.
    /// </summary>
    internal static System.Windows.Media.StreamGeometry CreateSoutheastArrow()
    {
        var geometry = new System.Windows.Media.StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(ArrowTail, isFilled: false, isClosed: false);
            context.BezierTo(ArrowCurveOut, ArrowCurveIn, ArrowTip, isStroked: true, isSmoothJoin: true);
            context.BeginFigure(ArrowHeadAcross, isFilled: false, isClosed: false);
            context.LineTo(ArrowTip, isStroked: true, isSmoothJoin: true);
            context.LineTo(ArrowHeadBack, isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        return geometry;
    }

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
