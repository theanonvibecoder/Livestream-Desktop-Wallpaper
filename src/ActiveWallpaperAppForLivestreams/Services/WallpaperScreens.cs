namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// One connected monitor. Device names are the values Windows reports, such as <c>\\.\DISPLAY1</c>.
/// </summary>
internal readonly record struct WallpaperScreen(
    string DeviceName,
    int Left,
    int Top,
    int Width,
    int Height,
    bool Primary)
{
    public string MenuLabel =>
        Primary
            ? $"Primary — {Width}×{Height}"
            : $"At {Left}, {Top} — {Width}×{Height}";
}

/// <summary>
/// Saved screen choice. An empty device list with <see cref="AllScreens"/> false means the primary screen only.
/// </summary>
internal readonly record struct WallpaperChoice(bool AllScreens, IReadOnlyList<string> DeviceNames)
{
    public static WallpaperChoice PrimaryOnly { get; } = new(false, Array.Empty<string>());
}

/// <summary>
/// Picks which monitors the one wallpaper window covers, and the rectangle around that set.
/// </summary>
internal static class WallpaperScreens
{
    /// <summary>Tray label. The checkmark stays, and the words say whether that screen is on.</summary>
    internal static string OnOffLabel(WallpaperScreen screen, bool on) =>
        (on ? "On — " : "Off — ") + screen.MenuLabel;

    internal static IReadOnlyList<WallpaperScreen> Connected()
    {
        var screens = new List<WallpaperScreen>();
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            if (screen.Bounds.Width <= 0 || screen.Bounds.Height <= 0)
            {
                continue;
            }

            screens.Add(new WallpaperScreen(
                screen.DeviceName,
                screen.Bounds.Left,
                screen.Bounds.Top,
                screen.Bounds.Width,
                screen.Bounds.Height,
                screen.Primary));
        }

        return screens;
    }

    internal static WallpaperChoice FromSettings(bool allScreens, IEnumerable<string>? deviceNames)
    {
        if (allScreens)
        {
            return new WallpaperChoice(true, Array.Empty<string>());
        }

        var names = new List<string>();
        if (deviceNames is not null)
        {
            foreach (var name in deviceNames)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var trimmed = name.Trim();
                if (names.Any(existing => SameDevice(existing, trimmed)))
                {
                    continue;
                }

                names.Add(trimmed);
            }
        }

        return new WallpaperChoice(false, names);
    }

    /// <summary>
    /// Screens to cover. A saved name that is not connected is skipped.
    /// When none of the saved names are connected, the primary screen is used and the saved names stay as they were.
    /// </summary>
    internal static IReadOnlyList<WallpaperScreen> Resolve(
        IReadOnlyList<WallpaperScreen> connected,
        WallpaperChoice choice)
    {
        if (connected.Count == 0)
        {
            return Array.Empty<WallpaperScreen>();
        }

        if (choice.AllScreens)
        {
            return connected;
        }

        if (choice.DeviceNames.Count == 0)
        {
            return new[] { PrimaryOrFirst(connected) };
        }

        var selected = new List<WallpaperScreen>();
        foreach (var name in choice.DeviceNames)
        {
            foreach (var screen in connected)
            {
                if (!SameDevice(screen.DeviceName, name) || screen.Width <= 0 || screen.Height <= 0)
                {
                    continue;
                }

                if (selected.Any(existing => SameDevice(existing.DeviceName, screen.DeviceName)))
                {
                    break;
                }

                selected.Add(screen);
                break;
            }
        }

        return selected.Count == 0
            ? new[] { PrimaryOrFirst(connected) }
            : selected;
    }

    internal static WallpaperScreen PrimaryOrFirst(IReadOnlyList<WallpaperScreen> connected)
    {
        foreach (var screen in connected)
        {
            if (screen.Primary && screen.Width > 0 && screen.Height > 0)
            {
                return screen;
            }
        }

        return connected[0];
    }

    internal readonly record struct Span(int Left, int Top, int Width, int Height);

    internal static Span Union(IReadOnlyList<WallpaperScreen> screens)
    {
        var left = screens.Min(screen => screen.Left);
        var top = screens.Min(screen => screen.Top);
        var right = screens.Max(screen => screen.Left + screen.Width);
        var bottom = screens.Max(screen => screen.Top + screen.Height);
        return new Span(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    /// <summary>Rectangles in window coordinates. A screen inside the bounding box that was not chosen is left out.</summary>
    internal static IReadOnlyList<(int X, int Y, int Width, int Height)> RegionRects(
        IReadOnlyList<WallpaperScreen> screens)
    {
        var union = Union(screens);
        var rects = new List<(int X, int Y, int Width, int Height)>(screens.Count);
        foreach (var screen in screens)
        {
            rects.Add((screen.Left - union.Left, screen.Top - union.Top, screen.Width, screen.Height));
        }

        return rects;
    }

    /// <summary>
    /// <paramref name="toggleAll"/> switches between every screen and the primary screen.
    /// A device name adds or removes that screen. The last remaining screen stays checked.
    /// Checking every connected screen is stored as all screens, so a monitor plugged in later is included.
    /// </summary>
    internal static WallpaperChoice Toggle(
        IReadOnlyList<WallpaperScreen> connected,
        WallpaperChoice current,
        string? deviceName,
        bool toggleAll)
    {
        if (connected.Count == 0)
        {
            return WallpaperChoice.PrimaryOnly;
        }

        if (toggleAll)
        {
            return current.AllScreens
                ? WallpaperChoice.PrimaryOnly
                : new WallpaperChoice(true, Array.Empty<string>());
        }

        if (string.IsNullOrWhiteSpace(deviceName)
            || !connected.Any(screen => SameDevice(screen.DeviceName, deviceName)))
        {
            return current.AllScreens
                ? new WallpaperChoice(true, Array.Empty<string>())
                : new WallpaperChoice(false, current.DeviceNames);
        }

        var selected = Resolve(connected, current)
            .Select(screen => screen.DeviceName)
            .ToList();
        var index = selected.FindIndex(name => SameDevice(name, deviceName));
        if (index >= 0)
        {
            if (selected.Count == 1)
            {
                return new WallpaperChoice(false, selected);
            }

            selected.RemoveAt(index);
        }
        else
        {
            selected.Add(deviceName);
        }

        if (selected.Count == connected.Count)
        {
            return new WallpaperChoice(true, Array.Empty<string>());
        }

        return new WallpaperChoice(false, selected);
    }

    private static bool SameDevice(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
