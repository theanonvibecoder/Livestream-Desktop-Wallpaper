namespace ActiveWallpaperAppForLivestreams.Models;

public sealed class AppSettings
{
    /// <summary>Canonical stream URL (watch/live/embed). Null/empty means use catalog default.</summary>
    public string? LastUrl { get; set; }

    /// <summary>Optional catalog stream id when the selection came from the curated list.</summary>
    public string? SelectedStreamId { get; set; }

    public bool Muted { get; set; } = true;

    public bool Paused { get; set; }

    /// <summary>
    /// When true, a finished lookup with nothing on air prints the desktop sentence.
    /// Missing from an older settings file keeps the sentence on.
    /// </summary>
    public bool ShowUnavailableNotice { get; set; } = true;
}
