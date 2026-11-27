using System.Globalization;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Recent catalog availability lines for the tray console. The probe schedule is unchanged.
/// </summary>
internal sealed class CheckProgressLog
{
    internal const string WindowTitle = "Livestream Checks Progress Log";

    internal const int MaxLines = 300;

    internal const string IdleSweepSummary = "No check is running.";

    internal const string WaitingMessage = "Waiting for the next check.";

    internal const string NoStreamsDueMessage = "No streams due.";

    internal const string CheckStoppedMessage = "Check stopped.";

    internal const string CheckFailedMessage = "Check failed.";

    private readonly object _gate = new();
    private readonly Queue<string> _lines = new();
    private string _sweepSummary = IdleSweepSummary;
    private event Action<string>? LineAdded;
    private event Action<string>? SweepSummaryChanged;

    internal void Write(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var line = $"{DateTime.Now:HH:mm:ss} {message.Trim()}";
        Action<string>? added;
        lock (_gate)
        {
            _lines.Enqueue(line);
            while (_lines.Count > MaxLines)
            {
                _lines.Dequeue();
            }

            added = LineAdded;
        }

        try
        {
            added?.Invoke(line);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not show a livestream check line: {ex.Message}");
        }
    }

    internal string SweepSummary
    {
        get
        {
            lock (_gate)
            {
                return _sweepSummary;
            }
        }
    }

    internal void SetSweepSummary(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            return;
        }

        var text = summary.Trim();
        Action<string>? changed;
        lock (_gate)
        {
            _sweepSummary = text;
            changed = SweepSummaryChanged;
        }

        try
        {
            changed?.Invoke(text);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not show the livestream check summary: {ex.Message}");
        }
    }

    internal void SubscribeSweepSummary(Action<string> handler)
    {
        lock (_gate)
        {
            SweepSummaryChanged += handler;
        }
    }

    internal void UnsubscribeSweepSummary(Action<string> handler)
    {
        lock (_gate)
        {
            SweepSummaryChanged -= handler;
        }
    }

    internal string[] Snapshot()
    {
        lock (_gate)
        {
            return _lines.ToArray();
        }
    }

    /// <summary>
    /// Copies the lines already stored and then delivers later lines. A line is not both copied and delivered.
    /// </summary>
    internal string[] Subscribe(Action<string> handler)
    {
        lock (_gate)
        {
            LineAdded += handler;
            return _lines.ToArray();
        }
    }

    internal void Unsubscribe(Action<string> handler)
    {
        lock (_gate)
        {
            LineAdded -= handler;
        }
    }

    /// <summary>
    /// One line for the Dustups Ranch pre-recorded list check. A single video keeps its title
    /// so the log names the row the tray menu just gained.
    /// </summary>
    internal static string FormatRecordingList(string? channelName, bool completed, int videoCount, string? singleTitle = null)
    {
        var name = string.IsNullOrWhiteSpace(channelName) ? "Dustups Ranch" : channelName.Trim();
        if (!completed)
        {
            return "Pre-recorded · " + name + " · unknown";
        }

        if (videoCount <= 0)
        {
            return "Pre-recorded · " + name + " · none";
        }

        if (videoCount == 1)
        {
            var title = string.IsNullOrWhiteSpace(singleTitle)
                ? null
                : string.Join(' ', singleTitle.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return title is null
                ? "Pre-recorded · " + name + " · 1 video"
                : "Pre-recorded · " + name + " · " + title;
        }

        return "Pre-recorded · " + name + " · " + videoCount.ToString(CultureInfo.InvariantCulture) + " videos";
    }

    internal static string FormatResult(string? name, bool? available, string? daylight = null)
    {
        var label = string.IsNullOrWhiteSpace(name) ? "Stream" : name.Trim();
        var outcome = available switch
        {
            true => "live",
            false => "not live",
            _ => "unknown"
        };
        var line = label + " · " + outcome;
        return string.IsNullOrWhiteSpace(daylight) ? line : line + " · " + daylight.Trim();
    }

    internal static string SweepFinishedMessage(int live, int notLive, int unknown) =>
        $"Done · {live} live · {notLive} not live · {unknown} unknown.";

    internal static string NextCheckMessage(TimeSpan delay, DateTime localNow)
    {
        if (delay < TimeSpan.FromMinutes(1))
        {
            return "Next check starts in under a minute.";
        }

        var when = localNow.Add(delay);
        var clock = when.ToString("h:mm tt", CultureInfo.InvariantCulture);
        return when.Date == localNow.Date
            ? $"Next check at {clock}."
            : $"Next check {when.ToString("ddd", CultureInfo.InvariantCulture)} at {clock}.";
    }
}
