namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Why the player is suspended. The user's Pause checkmark is a separate choice.
/// Sleep wins, then a fullscreen app, then quiet hours.
/// </summary>
internal static class PlaybackHold
{
    internal enum Kind
    {
        None,
        Sleep,
        Game,
        QuietHours
    }

    internal static Kind Choose(bool sessionLocked, bool gameHold, bool quietHours) =>
        sessionLocked ? Kind.Sleep
        : gameHold ? Kind.Game
        : quietHours ? Kind.QuietHours
        : Kind.None;

    internal static string? StatusPrefix(Kind kind) => kind switch
    {
        Kind.Sleep => "Paused for sleep",
        Kind.Game => "Paused for a game",
        Kind.QuietHours => "Paused for quiet hours",
        _ => null
    };

    internal static string StatusLine(Kind kind, bool userPaused, string name)
    {
        var prefix = StatusPrefix(kind);
        if (prefix is not null)
        {
            return prefix + ": " + name;
        }

        return (userPaused ? "Paused: " : "Playing: ") + name;
    }

    /// <summary>Tray tooltip word. A hold reason replaces playing and paused.</summary>
    internal static string TooltipWord(Kind kind, bool userPaused) => kind switch
    {
        Kind.Sleep => "paused for sleep",
        Kind.Game => "paused for a game",
        Kind.QuietHours => "paused for quiet hours",
        _ => userPaused ? "paused" : "playing"
    };
}
