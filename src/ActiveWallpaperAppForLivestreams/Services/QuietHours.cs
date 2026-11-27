using System.Globalization;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Local quiet window. It is off until the user turns it on. The check rides the existing
/// one-second foreground timer. A start equal to the end is an empty window.
/// </summary>
internal static class QuietHours
{
    internal const int DayMinutes = 24 * 60;
    internal const string MenuCaption = "Quiet hours…";
    internal const string EnabledCaption = "Quiet hours (on)…";
    internal const string NoticeTitle = "Quiet hours";

    /// <summary>Windows will not show a balloon for less than this, and the notice closes at this time.</summary>
    internal const int NoticeTimeoutMs = 10_000;

    internal static string Caption(bool enabled) => enabled ? EnabledCaption : MenuCaption;

    internal static int Normalize(int minutes)
    {
        if (minutes < 0)
        {
            return 0;
        }

        if (minutes >= DayMinutes)
        {
            return DayMinutes - 1;
        }

        return minutes;
    }

    internal static bool IsQuiet(bool enabled, int startMinutes, int endMinutes, TimeSpan localTime)
    {
        if (!enabled)
        {
            return false;
        }

        var start = Normalize(startMinutes);
        var end = Normalize(endMinutes);
        if (start == end)
        {
            return false;
        }

        var now = (int)Math.Floor(localTime.TotalMinutes);
        if (now < 0)
        {
            now = 0;
        }
        else if (now >= DayMinutes)
        {
            now %= DayMinutes;
        }

        if (start < end)
        {
            return now >= start && now < end;
        }

        return now >= start || now < end;
    }

    internal static string Format(int minutes)
    {
        minutes = Normalize(minutes);
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60:00}:{minutes % 60:00}");
    }

    internal static bool TryParse(string? text, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minute))
        {
            return false;
        }

        if (hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return false;
        }

        minutes = (hour * 60) + minute;
        return true;
    }

    /// <summary>
    /// The first sample only catches up with a window that is already open. Starting the app
    /// during quiet hours does not pop a notice. A later change does.
    /// </summary>
    internal static bool ShouldAnnounce(bool initialSample, bool changed) =>
        changed && !initialSample;

    /// <summary>
    /// One sentence for the tray balloon. It names the pause the user will actually see,
    /// and it does not say the wallpaper is playing when sleep, a fullscreen app, or Pause still holds it.
    /// </summary>
    internal static string NoticeBody(
        bool entering,
        int endMinutes,
        PlaybackHold.Kind otherHold,
        bool userPaused,
        bool noLiveStream)
    {
        if (entering)
        {
            return "Quiet hours started. The wallpaper is paused until " + Format(endMinutes) + ".";
        }

        if (otherHold == PlaybackHold.Kind.Sleep)
        {
            return "Quiet hours ended. The wallpaper stays paused while the screen is locked.";
        }

        if (otherHold == PlaybackHold.Kind.Game)
        {
            return "Quiet hours ended. The wallpaper stays paused while a fullscreen app is in front.";
        }

        if (userPaused)
        {
            return "Quiet hours ended. Your pause is still on.";
        }

        if (noLiveStream)
        {
            return "Quiet hours ended.";
        }

        return "Quiet hours ended. The wallpaper is playing again.";
    }
}
