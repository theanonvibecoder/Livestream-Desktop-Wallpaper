namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Optional night dimming that follows the playing site's daytime window.
/// Off by default. It changes the picture brightness and leaves volume alone.
/// </summary>
internal static class BrightnessSchedule
{
    internal const string MenuCaption = "Dim at the site's night";

    /// <summary>Night picture uses this share of the chosen brightness.</summary>
    internal const double NightShare = 0.6;

    internal static string Caption(bool enabled) =>
        enabled ? MenuCaption + " (on)" : MenuCaption;

    internal static bool IsSiteNight(string? timeZoneId, DateTimeOffset now)
    {
        var id = StreamDaylight.NormalizeZone(timeZoneId);
        if (id is null || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return false;
        }

        try
        {
            var local = TimeZoneInfo.ConvertTime(now, zone);
            var time = TimeOnly.FromDateTime(local.DateTime);
            return time < StreamDaylight.DayStart || time >= StreamDaylight.DayEnd;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static int EffectiveBrightness(bool scheduleOn, int maxBrightness, string? timeZoneId, DateTimeOffset now)
    {
        var brightness = Math.Clamp(maxBrightness, 0, 100);
        if (!scheduleOn || !IsSiteNight(timeZoneId, now))
        {
            return brightness;
        }

        return Math.Clamp((int)Math.Round(brightness * NightShare), 0, 100);
    }
}
