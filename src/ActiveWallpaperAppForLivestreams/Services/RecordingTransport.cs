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

    public static bool OffersTimeline(string? selectedStreamId, bool knownRecording) =>
        string.IsNullOrWhiteSpace(selectedStreamId) && knownRecording;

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
