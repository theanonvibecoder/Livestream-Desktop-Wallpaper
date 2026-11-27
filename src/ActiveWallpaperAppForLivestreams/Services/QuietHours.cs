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
}
