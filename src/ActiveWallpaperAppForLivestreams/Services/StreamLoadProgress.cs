using System.Globalization;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Desktop loading message for a livestream. The percent approaches a cap for the
/// current stage and never claims the picture is up.
/// </summary>
public static class StreamLoadProgress
{
    public enum Phase
    {
        FindingBroadcast,
        OpeningPlayer,
        WaitingForPicture,
    }

    public readonly record struct Estimate(int Percent, string Message);

    public const int FindingStart = 8;

    public const int FindingCap = 36;

    public const int OpeningStart = 42;

    public const int OpeningCap = 64;

    public const int PictureStart = 70;

    public const int PictureCap = 92;

    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(250);

    public static readonly TimeSpan OpeningExpectation = TimeSpan.FromSeconds(3);

    public static readonly TimeSpan PictureExpectation = TimeSpan.FromSeconds(12);

    public static int EstimatePercent(Phase phase, TimeSpan elapsed)
    {
        var (start, cap, expected) = phase switch
        {
            Phase.FindingBroadcast => (FindingStart, FindingCap, YouTubeUrlHelper.LiveLookupTimeout),
            Phase.OpeningPlayer => (OpeningStart, OpeningCap, OpeningExpectation),
            _ => (PictureStart, PictureCap, PictureExpectation),
        };

        var seconds = expected.TotalSeconds <= 0 ? 0 : Math.Max(0, elapsed.TotalSeconds) / expected.TotalSeconds;
        var fraction = 1 - Math.Exp(-seconds);
        var percent = (int)Math.Round(start + ((cap - start) * fraction));
        if (percent < start)
        {
            percent = start;
        }

        if (percent > cap)
        {
            percent = cap;
        }

        return percent;
    }

    public static Estimate EstimateFor(Phase phase, TimeSpan elapsed, string? streamName)
    {
        var percent = EstimatePercent(phase, elapsed);
        return new Estimate(percent, FormatMessage(streamName, phase, percent));
    }

    public static string FormatMessage(string? streamName, Phase phase, int percent)
    {
        var bounded = Math.Clamp(percent, 0, PictureCap);
        var name = NormalizeName(streamName);
        var title = name is null
            ? "Loading the livestream."
            : "Loading \"" + name + "\".";
        return title + " About " + bounded.ToString(CultureInfo.InvariantCulture) + "% — " + PhaseLabel(phase) + ".";
    }

    public static string PhaseLabel(Phase phase) => phase switch
    {
        Phase.FindingBroadcast => "finding the livestream",
        Phase.OpeningPlayer => "opening the player",
        _ => "waiting for the picture",
    };

    /// <summary>A frame is on screen when the embed has decoded video, or playback has moved.</summary>
    public static bool PictureIsReady(int? videoWidth, int? readyState, double? currentSeconds) =>
        (videoWidth is > 0 && readyState is >= 2) || currentSeconds is > 0.25;

    public static string? NormalizeName(string? streamName)
    {
        if (string.IsNullOrWhiteSpace(streamName))
        {
            return null;
        }

        var name = string.Join(' ', streamName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name.Length == 0 ? null : name;
    }
}
