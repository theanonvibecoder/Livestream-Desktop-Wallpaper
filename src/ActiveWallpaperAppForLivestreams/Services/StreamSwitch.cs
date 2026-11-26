namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A playing livestream stays on screen until a different pick is confirmed on air.
/// </summary>
internal static class StreamSwitch
{
    internal enum Decision
    {
        ReplaceNow,
        ConfirmFirst,
    }

    internal const string UnavailableTitle = "Livestream isn't available";

    internal const string UncheckedTitle = "Couldn't check livestream";

    /// <summary>
    /// Confirm first only when a working stream would be replaced by a different livestream
    /// whose broadcast is not known yet. The same stream, a recording, and an idle desktop replace immediately.
    /// </summary>
    internal static Decision Choose(bool workingPlayback, bool sameTarget, bool needsLiveConfirmation) =>
        workingPlayback && !sameTarget && needsLiveConfirmation
            ? Decision.ConfirmFirst
            : Decision.ReplaceNow;

    /// <summary>
    /// Catalog livestreams need an on-air answer. A saved recording is a chosen video.
    /// A channel live page has no id to check, so it cannot be held for a confirmation that will never arrive.
    /// </summary>
    internal static bool CatalogNeedsConfirmation(bool recording, string? playbackKind) =>
        !recording && playbackKind is "channel-live-embed" or "video-embed";

    /// <summary>
    /// A pasted watch URL may be a recording. A channel live embed can be looked up.
    /// A channel live page without a channel id cannot, so it switches immediately.
    /// </summary>
    internal static bool PastedUrlNeedsConfirmation(string? playbackKind) =>
        playbackKind is "channel-live-embed";

    internal static string Detail(string? name)
    {
        var clean = string.IsNullOrWhiteSpace(name)
            ? null
            : string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var shown = clean is null
            ? "That livestream"
            : clean.Length <= 36 ? clean : clean[..33] + "…";
        return shown + ". The current one stays on.";
    }

}
