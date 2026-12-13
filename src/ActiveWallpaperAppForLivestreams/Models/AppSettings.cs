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

    /// <summary>
    /// Brightness cap from 0 to 100. 100 leaves the video unchanged. This does not change the volume.
    /// Missing from an older settings file means full brightness.
    /// </summary>
    public int MaxBrightness { get; set; } = 100;

    /// <summary>
    /// When true, the picture dims outside the playing site's daytime window.
    /// Missing from an older settings file keeps this off. Volume is not changed.
    /// </summary>
    public bool DimAtSiteNight { get; set; }

    /// <summary>
    /// When true, the wallpaper suspends between <see cref="QuietHoursStartMinutes"/> and
    /// <see cref="QuietHoursEndMinutes"/> in local time. Missing from an older settings file means off.
    /// </summary>
    public bool QuietHoursEnabled { get; set; }

    /// <summary>Minutes from local midnight, 0 through 1439. The default window starts at 22:00.</summary>
    public int QuietHoursStartMinutes { get; set; } = 22 * 60;

    /// <summary>
    /// Minutes from local midnight, 0 through 1439. The default window ends at 07:00.
    /// The same minute as the start is an empty window.
    /// </summary>
    public int QuietHoursEndMinutes { get; set; } = 7 * 60;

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
    /// When true, a donation or About page may open on a host that is not in the catalog.
    /// Missing from an older settings file keeps this off. Turning it on is advised against.
    /// </summary>
    public bool AllowUnexpectedDonationHosts { get; set; }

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
    /// Last few catalog stream ids that were played, newest first. This is history, not a pin list.
    /// </summary>
    public List<string> RecentStreamIds { get; set; } = new();

    /// <summary>Last live chat window left edge, in device-independent pixels. Chat itself stays closed at the next launch.</summary>
    public double? LiveChatLeft { get; set; }

    /// <summary>Last live chat window top edge, in device-independent pixels.</summary>
    public double? LiveChatTop { get; set; }

    /// <summary>Last live chat window width.</summary>
    public double? LiveChatWidth { get; set; }

    /// <summary>Last live chat window height.</summary>
    public double? LiveChatHeight { get; set; }

    /// <summary>
    /// Program version that last wrote this file, such as <c>v0.4.0.5</c>.
    /// Missing from an older file means those choices were saved before a version was stored.
    /// </summary>
    public string? AppVersion { get; set; }
}
