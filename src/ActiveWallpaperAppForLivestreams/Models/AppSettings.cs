namespace ActiveWallpaperAppForLivestreams.Models;

public sealed class AppSettings
{
    /// <summary>Canonical stream URL (watch/live/embed). Null/empty means use catalog default.</summary>
    public string? LastUrl { get; set; }

    /// <summary>Optional catalog stream id when the selection came from the curated list.</summary>
    public string? SelectedStreamId { get; set; }

    /// <summary>
    /// When true, the desktop stays blank and no livestream plays. Missing from an older
    /// settings file means a stream is still selected. Restart keeps this choice until a stream is picked.
    /// </summary>
    public bool NoLiveStream { get; set; }

    public bool Muted { get; set; } = true;

    /// <summary>
    /// Playback level from 0 to 100, used when audio is on. Mute is separate and wins while it is on.
    /// Missing from an older settings file means full volume.
    /// </summary>
    public int Volume { get; set; } = 100;

    public bool Paused { get; set; }

    /// <summary>
    /// When true, a finished lookup with nothing on air prints the desktop sentence.
    /// Missing from an older settings file keeps the sentence on.
    /// </summary>
    public bool ShowUnavailableNotice { get; set; } = true;

    /// <summary>
    /// When true, startup plays the first catalog livestream a check has marked live.
    /// Missing from an older settings file keeps this on. A saved false stays off.
    /// </summary>
    public bool AutoSwitchToFirstAvailable { get; set; } = true;

    /// <summary>
    /// When true, the next start deletes the WebView2 folder under Local AppData, then clears this flag.
    /// That folder holds YouTube playback data on this PC. It is not deleted until the browser has exited.
    /// </summary>
    public bool ClearWebViewDataOnNextStart { get; set; }

    /// <summary>
    /// When true, the wallpaper covers every connected screen.
    /// When false, <see cref="WallpaperScreenDeviceNames"/> lists the screens, and an empty list means the primary screen only.
    /// </summary>
    public bool WallpaperAllScreens { get; set; }

    /// <summary>Windows device names, such as <c>\\.\DISPLAY1</c>. Ignored while <see cref="WallpaperAllScreens"/> is true.</summary>
    public List<string> WallpaperScreenDeviceNames { get; set; } = new();

    /// <summary>
    /// Older files stored stream ids here. Load clears the list and rewrites the file. The menu does not pin.
    /// </summary>
    public List<string> PinnedStreamIds { get; set; } = new();

    /// <summary>
    /// Program version that last wrote this file, such as <c>v0.3.0.12</c>.
    /// Missing from an older file means those choices were saved before a version was stored.
    /// </summary>
    public string? AppVersion { get; set; }
}
