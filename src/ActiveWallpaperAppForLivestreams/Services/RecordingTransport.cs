using System.Globalization;
using System.Text.Json;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Pause, jumps, and a timeline for a pre-recorded video. A catalog livestream has no timeline.
/// </summary>
public static class RecordingTransport
{
    public const string WindowTitle = "Recording transport";

    public const double ShortJumpSeconds = 15;

    public const double LongJumpSeconds = 60;

    /// <summary>A livestream reports an unbounded duration. Archives longer than this are left without a slider.</summary>
    public const double MaxDurationSeconds = 48 * 60 * 60;

    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>Top-left of a window pinned to a desktop rectangle's bottom-right corner.</summary>
    public readonly record struct DesktopCorner(double Left, double Top);

    /// <summary>
    /// Puts the window's bottom-right on the usable desktop's bottom-right, beside the system tray.
    /// A window that cannot fit is pulled back so its top-left stays inside that area.
    /// </summary>
    public static DesktopCorner BottomRight(
        double areaLeft,
        double areaTop,
        double areaRight,
        double areaBottom,
        double windowWidth,
        double windowHeight)
    {
        if (!double.IsFinite(windowWidth) || windowWidth < 0)
        {
            windowWidth = 0;
        }

        if (!double.IsFinite(windowHeight) || windowHeight < 0)
        {
            windowHeight = 0;
        }

        var left = areaRight - windowWidth;
        var top = areaBottom - windowHeight;
        if (left < areaLeft)
        {
            left = areaLeft;
        }

        if (top < areaTop)
        {
            top = areaTop;
        }

        return new DesktopCorner(left, top);
    }

    public readonly record struct PlaybackSample(double? CurrentSeconds, double? DurationSeconds)
    {
        public static PlaybackSample Missing => new(null, null);
    }

    public readonly record struct TransportView(
        string Heading,
        string Readout,
        string PauseLabel,
        string Hint,
        bool CanPause,
        bool CanSeek,
        double SliderValue,
        double SliderMaximum);

    /// <summary>
    /// Previous or next Dustups Ranch recording. Direction is -1 or 1.
    /// The ends of the list stay on the current recording.
    /// </summary>
    public static Models.CatalogStream? NeighborRecording(
        IReadOnlyList<Models.CatalogStream> recordings,
        string? currentUrl,
        int direction)
    {
        if (recordings.Count == 0 || direction is not (-1 or 1) || string.IsNullOrWhiteSpace(currentUrl))
        {
            return null;
        }

        var index = -1;
        for (var i = 0; i < recordings.Count; i++)
        {
            if (string.Equals(recordings[i].Url, currentUrl, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return null;
        }

        var next = index + direction;
        if (next < 0 || next >= recordings.Count)
        {
            return null;
        }

        var candidate = recordings[next];
        if (candidate.ChannelId is null
            || !string.Equals(candidate.ChannelId, RecordedBroadcasts.DustupsRanchChannelId, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(candidate.Id)
            || !candidate.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return candidate;
    }

    public static bool OffersTimeline(string? selectedStreamId, bool knownRecording) =>
        string.IsNullOrWhiteSpace(selectedStreamId) && knownRecording;

    /// <summary>
    /// The tray item is only for a saved recording. A catalog livestream, None, and a custom URL
    /// that is not one of those recordings leave it hidden.
    /// </summary>
    public static bool ShowTransportMenu(bool noLiveStream, string? selectedStreamId, bool knownRecording) =>
        !noLiveStream && OffersTimeline(selectedStreamId, knownRecording);

    public static bool HasFiniteDuration(double? duration) =>
        duration is > 0
        && double.IsFinite(duration.Value)
        && duration.Value <= MaxDurationSeconds;

    public static double ClampSeconds(double seconds, double? duration)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
        {
            seconds = 0;
        }

        if (HasFiniteDuration(duration) && seconds > duration!.Value)
        {
            return duration.Value;
        }

        return seconds;
    }

    public static double JumpBy(double current, double delta, double? duration) =>
        ClampSeconds(current + delta, duration);

    public static string FormatClock(double? seconds)
    {
        if (seconds is not double value || !double.IsFinite(value) || value < 0)
        {
            return "—";
        }

        var whole = TimeSpan.FromSeconds(Math.Floor(value));
        if (whole.TotalHours >= 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)whole.TotalHours}:{whole.Minutes:00}:{whole.Seconds:00}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{(int)whole.TotalMinutes}:{whole.Seconds:00}");
    }

    public static string FormatReadout(double? current, double? duration) =>
        FormatClock(current) + " of " + FormatClock(duration);

    public static TransportView Create(string? name, bool paused, bool available, PlaybackSample sample)
    {
        var canSeek = available && HasFiniteDuration(sample.DurationSeconds);
        var sliderMax = canSeek ? sample.DurationSeconds!.Value : 1;
        var sliderValue = canSeek ? ClampSeconds(sample.CurrentSeconds ?? 0, sample.DurationSeconds) : 0;
        return new TransportView(
            Heading: available
                ? (string.IsNullOrWhiteSpace(name) ? "Pre-recorded video" : name.Trim())
                : "No pre-recorded video is playing",
            Readout: available ? FormatReadout(sample.CurrentSeconds, sample.DurationSeconds) : "— of —",
            PauseLabel: paused ? "Resume" : "Pause",
            Hint: !available
                ? "Pause and the timeline are for a pre-recorded video. A livestream stays on its own."
                : !canSeek
                    ? "Waiting for the video timeline."
                    : "The wallpaper keeps playing behind the desktop. This window stays open while you move through the recording.",
            CanPause: available,
            CanSeek: canSeek,
            SliderValue: sliderValue,
            SliderMaximum: sliderMax);
    }

    public static PlaybackSample ParseSample(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim().Equals("null", StringComparison.Ordinal))
        {
            return PlaybackSample.Missing;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return PlaybackSample.Missing;
            }

            return new PlaybackSample(
                ReadSeconds(doc.RootElement, "current", allowZero: true),
                ReadSeconds(doc.RootElement, "duration", allowZero: false));
        }
        catch (JsonException)
        {
            return PlaybackSample.Missing;
        }
    }

    private static double? ReadSeconds(JsonElement root, string name, bool allowZero)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number))
        {
            return null;
        }

        if (!double.IsFinite(number) || number < 0)
        {
            return null;
        }

        if (!allowZero && !HasFiniteDuration(number))
        {
            return null;
        }

        if (allowZero && number > MaxDurationSeconds)
        {
            return null;
        }

        return number;
    }
}
