using System.Globalization;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Daytime at a catalog site, shown in the user's local time. An unknown or unusable zone is skipped.
/// The window is 7:00–19:00 in the site's zone, an estimate rather than a sunrise calculation.
/// </summary>
internal static class StreamDaylight
{
    internal static readonly TimeOnly DayStart = new(7, 0);

    internal static readonly TimeOnly DayEnd = new(19, 0);

    internal static string? NormalizeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        var id = timeZoneId.Trim();
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out _) ? id : null;
    }

    internal static string? TryDescribe(string? timeZoneId, DateTimeOffset userNow, TimeZoneInfo? userZone = null)
    {
        var id = NormalizeZone(timeZoneId);
        if (id is null || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return null;
        }

        return Describe(id, zone, userNow, userZone, brief: false);
    }

    /// <summary>Short form for the checks log. The clock times are still the user's local time.</summary>
    internal static string? TryDescribeBrief(string? timeZoneId, DateTimeOffset userNow, TimeZoneInfo? userZone = null)
    {
        var id = NormalizeZone(timeZoneId);
        if (id is null || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return null;
        }

        return Describe(id, zone, userNow, userZone, brief: true);
    }

    private static string? Describe(
        string id,
        TimeZoneInfo zone,
        DateTimeOffset userNow,
        TimeZoneInfo? userZone,
        bool brief)
    {
        userZone ??= TimeZoneInfo.Local;
        try
        {
            var streamNow = TimeZoneInfo.ConvertTime(userNow, zone);
            var date = DateOnly.FromDateTime(streamNow.DateTime);
            var start = ToUserLocal(date, DayStart, zone, userZone);
            var end = ToUserLocal(date, DayEnd, zone, userZone);
            var startText = start.ToString("h:mm tt", CultureInfo.InvariantCulture);
            var endText = end.ToString("h:mm tt", CultureInfo.InvariantCulture);
            if (brief)
            {
                return $"{ShortZoneName(zone, id)} · day {startText}–{endText}";
            }

            return $"{ZoneCaption(zone, streamNow)}. Daytime there is about {startText}–{endText} your time.";
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// A short label: the word before " Time (" when the display name has one, otherwise the city in the id.
    /// </summary>
    internal static string ShortZoneName(TimeZoneInfo zone, string? zoneId = null)
    {
        var name = zone.DisplayName;
        if (name.StartsWith("(UTC", StringComparison.Ordinal))
        {
            var close = name.IndexOf(')');
            if (close >= 0 && close + 1 < name.Length)
            {
                name = name[(close + 1)..].TrimStart();
            }
        }

        const string marker = " Time (";
        var at = name.IndexOf(marker, StringComparison.Ordinal);
        if (at > 0)
        {
            return name[..at].Trim();
        }

        return CityFromId(string.IsNullOrWhiteSpace(zoneId) ? zone.Id : zoneId);
    }

    internal static string CityFromId(string id)
    {
        var slash = id.LastIndexOf('/');
        var city = (slash >= 0 ? id[(slash + 1)..] : id).Replace('_', ' ').Trim();
        return city.Length == 0 ? id : city;
    }

    /// <summary>Windows display name without its standard-offset prefix, plus the offset in effect now.</summary>
    internal static string ZoneCaption(TimeZoneInfo zone, DateTimeOffset instantInZone)
    {
        var name = zone.DisplayName;
        if (name.StartsWith("(UTC", StringComparison.Ordinal))
        {
            var close = name.IndexOf(')');
            if (close >= 0 && close + 1 < name.Length)
            {
                name = name[(close + 1)..].TrimStart();
            }
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            name = zone.Id;
        }

        return name + ", " + FormatOffset(zone.GetUtcOffset(instantInZone));
    }

    internal static string FormatOffset(TimeSpan offset)
    {
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        return abs.Minutes == 0
            ? $"UTC{sign}{abs.Hours}"
            : $"UTC{sign}{abs.Hours}:{abs.Minutes:00}";
    }

    private static DateTimeOffset ToUserLocal(DateOnly date, TimeOnly time, TimeZoneInfo streamZone, TimeZoneInfo userZone)
    {
        var unspecified = date.ToDateTime(time);
        var utc = TimeZoneInfo.ConvertTimeToUtc(unspecified, streamZone);
        return TimeZoneInfo.ConvertTime(new DateTimeOffset(utc, TimeSpan.Zero), userZone);
    }
}
