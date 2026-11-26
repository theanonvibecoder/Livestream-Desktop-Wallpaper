using System.Windows;
using System.Windows.Media;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class TrayPointerCueTests
{
    [Fact]
    public void Duration_IsAShortCue()
    {
        Assert.True(TrayPointerCue.DurationIsShortAttention);
        Assert.Equal(TimeSpan.FromSeconds(6), TrayPointerCue.Duration);
        Assert.InRange(TrayPointerCue.HeightDip, 40, 64);
    }

    [Fact]
    public void Place_PointsAtTheTrayCornerForEachTaskbarEdge()
    {
        var bounds = new Rect(0, 0, 1920, 1080);
        var cue = new Size(TrayPointerCue.WidthDip, TrayPointerCue.HeightDip);

        var bottom = TrayPointerCue.Place(
            bounds,
            new Rect(0, 0, 1920, 1040),
            cue.Width,
            cue.Height,
            TrayPointerCue.MarginDip);
        Assert.Equal(TrayPointerCue.TaskbarEdge.Bottom, bottom.Edge);
        Assert.Equal(1920 - cue.Width - TrayPointerCue.MarginDip - TrayPointerCue.ToastClearanceDip, bottom.Left);
        Assert.Equal(1040 - cue.Height - TrayPointerCue.MarginDip, bottom.Top);
        var bottomArrow = TrayPointerCue.ArrowFor(bottom.Edge);
        Assert.Equal(TrayPointerCue.SoutheastArrowGlyph, bottomArrow.Glyph);
        Assert.Equal(0, bottomArrow.AngleDegrees);
        Assert.True(bottomArrow.OnRight);
        Assert.True(bottomArrow.AlongBottom);
        Assert.True(bottomArrow.NudgeX > 0 && bottomArrow.NudgeY > 0);
        Assert.True(bottom.Left + cue.Width <= 1920 - TrayPointerCue.MarginDip - 396);

        var top = TrayPointerCue.Place(
            bounds,
            new Rect(0, 40, 1920, 1040),
            cue.Width,
            cue.Height,
            TrayPointerCue.MarginDip);
        Assert.Equal(TrayPointerCue.TaskbarEdge.Top, top.Edge);
        Assert.Equal(bottom.Left, top.Left);
        Assert.Equal(40 + TrayPointerCue.MarginDip, top.Top);
        var topArrow = TrayPointerCue.ArrowFor(top.Edge);
        Assert.Equal(TrayPointerCue.NortheastArrowGlyph, topArrow.Glyph);
        Assert.Equal(-90, topArrow.AngleDegrees);
        Assert.True(topArrow.OnRight);
        Assert.False(topArrow.AlongBottom);
        Assert.True(topArrow.NudgeX > 0 && topArrow.NudgeY < 0);

        var left = TrayPointerCue.Place(
            bounds,
            new Rect(48, 0, 1872, 1080),
            cue.Width,
            cue.Height,
            TrayPointerCue.MarginDip);
        Assert.Equal(TrayPointerCue.TaskbarEdge.Left, left.Edge);
        Assert.Equal(48 + TrayPointerCue.MarginDip, left.Left);
        var leftArrow = TrayPointerCue.ArrowFor(left.Edge);
        Assert.Equal(TrayPointerCue.SouthwestArrowGlyph, leftArrow.Glyph);
        Assert.Equal(90, leftArrow.AngleDegrees);
        Assert.False(leftArrow.OnRight);
        Assert.True(leftArrow.AlongBottom);
        Assert.True(leftArrow.NudgeX < 0 && leftArrow.NudgeY > 0);

        var right = TrayPointerCue.Place(
            bounds,
            new Rect(0, 0, 1872, 1080),
            cue.Width,
            cue.Height,
            TrayPointerCue.MarginDip);
        Assert.Equal(TrayPointerCue.TaskbarEdge.Right, right.Edge);
        Assert.Equal(1872 - cue.Width - TrayPointerCue.MarginDip - TrayPointerCue.ToastClearanceDip, right.Left);
        var rightArrow = TrayPointerCue.ArrowFor(right.Edge);
        Assert.Equal(TrayPointerCue.SoutheastArrowGlyph, rightArrow.Glyph);
        Assert.Equal(0, rightArrow.AngleDegrees);
        Assert.True(rightArrow.OnRight);
        Assert.True(rightArrow.AlongBottom);
        Assert.True(rightArrow.NudgeX > 0 && rightArrow.NudgeY > 0);

        var narrow = TrayPointerCue.Place(
            new Rect(0, 0, 500, 400),
            new Rect(0, 0, 500, 360),
            cue.Width,
            cue.Height,
            TrayPointerCue.MarginDip);
        Assert.Equal(TrayPointerCue.MarginDip, narrow.Left);
    }

    [Fact]
    public void SoutheastArrow_IsAnOpenStrokeIntoTheLowerRightCorner()
    {
        Assert.True(TrayPointerCue.ArrowTip.X > TrayPointerCue.ArrowTail.X);
        Assert.True(TrayPointerCue.ArrowTip.Y > TrayPointerCue.ArrowTail.Y);
        Assert.Equal(TrayPointerCue.ArrowTip.X, Math.Max(TrayPointerCue.ArrowHeadAcross.X, TrayPointerCue.ArrowHeadBack.X));
        Assert.Equal(TrayPointerCue.ArrowTip.Y, Math.Max(TrayPointerCue.ArrowHeadAcross.Y, TrayPointerCue.ArrowHeadBack.Y));
        Assert.InRange(TrayPointerCue.ArrowStrokeDip, 3, 4);
        Assert.InRange(TrayPointerCue.ArrowCornerInsetDip, 0, 4);
        Assert.True(TrayPointerCue.ArrowSizeDip - TrayPointerCue.ArrowTip.X <= TrayPointerCue.ArrowStrokeDip);
        Assert.True(DistanceFromLine(TrayPointerCue.ArrowCurveOut, TrayPointerCue.ArrowTail, TrayPointerCue.ArrowTip) > 3);

        var geometry = TrayPointerCue.CreateSoutheastArrow();
        Assert.True(geometry.Bounds.Right - geometry.Bounds.Left > 12);
        Assert.True(geometry.Bounds.Bottom - geometry.Bounds.Top > 12);
        Assert.Equal(TrayPointerCue.ArrowTip.X, geometry.Bounds.Right, 3);
        Assert.Equal(TrayPointerCue.ArrowTip.Y, geometry.Bounds.Bottom, 3);
        Assert.DoesNotContain("\u25BC", TrayPointerCue.SoutheastArrowGlyph);
    }

    private static double DistanceFromLine(Point point, Point start, Point end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return Math.Abs(((point.X - start.X) * dy) - ((point.Y - start.Y) * dx)) / length;
    }

    [Fact]
    public void ChoosePalette_UsesSystemColorsInHighContrast_AndOpaquePairsOtherwise()
    {
        var contrast = TrayPointerCue.ChoosePalette(highContrast: true, appsUseLightTheme: false, animationsEnabled: false);
        Assert.Equal(SystemColors.WindowColor, contrast.Background);
        Assert.Equal(SystemColors.WindowTextColor, contrast.Foreground);
        Assert.Equal(SystemColors.HighlightColor, contrast.Accent);
        Assert.False(contrast.Animate);

        var light = TrayPointerCue.ChoosePalette(highContrast: false, appsUseLightTheme: true, animationsEnabled: true);
        Assert.Equal(255, light.Background.R);
        Assert.Equal(Color.FromRgb(0, 99, 47), light.Accent);
        Assert.True(light.Animate);

        var dark = TrayPointerCue.ChoosePalette(highContrast: false, appsUseLightTheme: false, animationsEnabled: true);
        Assert.Equal(Color.FromRgb(32, 32, 32), dark.Background);
        Assert.Equal(Color.FromRgb(126, 231, 160), dark.Accent);

        var unknown = TrayPointerCue.ChoosePalette(highContrast: false, appsUseLightTheme: null, animationsEnabled: true);
        Assert.Equal(light.Background, unknown.Background);
        Assert.Equal(light.Accent, unknown.Accent);
    }

    [Fact]
    public void ToDips_DividesPixelsByTheMonitorScale()
    {
        var dips = TrayPointerCue.ToDips(new System.Drawing.Rectangle(100, 40, 200, 80), 2);
        Assert.Equal(new Rect(50, 20, 100, 40), dips);
        var fallback = TrayPointerCue.ToDips(new System.Drawing.Rectangle(0, 0, 10, 10), 0);
        Assert.Equal(new Rect(0, 0, 10, 10), fallback);
    }
}
