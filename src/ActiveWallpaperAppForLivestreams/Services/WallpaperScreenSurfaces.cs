using System.Windows.Threading;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Keeps one spanning wallpaper window when selected screens share a scale.
/// When scales differ, each selected screen is drawn at its own scale.
/// </summary>
internal sealed class WallpaperScreenSurfaces : IDisposable
{
    private readonly WallpaperHost _host;
    private readonly List<(WallpaperSliceWindow Window, DesktopWallpaper Desktop, WallpaperScreen Screen)> _slices = [];
    private readonly DispatcherTimer _sync;
    private bool _mixed;
    private bool _disposed;
    private bool _syncing;

    internal WallpaperScreenSurfaces(WallpaperHost host)
    {
        _host = host;
        _sync = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _sync.Tick += (_, _) => _ = SyncAsync();
    }

    internal void Apply(DesktopWallpaper desktop, IReadOnlyList<WallpaperScreen> screens)
    {
        if (_disposed)
        {
            return;
        }

        if (screens.Count == 0)
        {
            ClearSlices();
            _mixed = false;
            _host.ClearScreenSlice();
            desktop.Place(screens);
            _sync.Stop();
            return;
        }

        var scales = screens.Select(screen => DesktopWallpaper.ScaleForScreen(screen)).ToArray();
        if (!WallpaperScreenLayout.UsePerScreenWindows(screens.Count, scales))
        {
            ClearSlices();
            _mixed = false;
            _host.ClearScreenSlice();
            desktop.Place(screens);
            _sync.Stop();
            return;
        }

        _mixed = true;
        var owner = WallpaperScreenLayout.OwnerScreen(screens);
        desktop.Place([owner]);
        var ownerScale = DesktopWallpaper.ScaleForScreen(owner);
        var union = WallpaperScreens.Union(screens);
        var ownerSlice = WallpaperScreenLayout.SliceForScreen(union, owner, ownerScale);
        _host.ApplyScreenSlice(ownerSlice);

        var others = screens
            .Where(screen => !string.Equals(screen.DeviceName, owner.DeviceName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Reconcile(others, union);
        if (!_sync.IsEnabled)
        {
            _sync.Start();
        }

        _ = SyncAsync();
        AppLog.Info("Wallpaper draws each selected screen at that screen's own scale.");
    }

    private void Reconcile(IReadOnlyList<WallpaperScreen> others, WallpaperScreens.Span union)
    {
        for (var i = _slices.Count - 1; i >= 0; i--)
        {
            if (others.Any(screen => string.Equals(screen.DeviceName, _slices[i].Screen.DeviceName, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            _slices[i].Desktop.Dispose();
            _slices[i].Window.CloseSlice();
            _slices.RemoveAt(i);
        }

        foreach (var screen in others)
        {
            var existing = _slices.FindIndex(item =>
                string.Equals(item.Screen.DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase));
            WallpaperSliceWindow window;
            DesktopWallpaper desktop;
            if (existing >= 0)
            {
                window = _slices[existing].Window;
                desktop = _slices[existing].Desktop;
                _slices[existing] = (window, desktop, screen);
            }
            else
            {
                window = new WallpaperSliceWindow(screen.DeviceName);
                desktop = new DesktopWallpaper(window);
                _slices.Add((window, desktop, screen));
            }

            var scale = DesktopWallpaper.ScaleForScreen(screen);
            var slice = WallpaperScreenLayout.SliceForScreen(union, screen, scale);
            window.ApplySlice(slice, screen.Width / scale, screen.Height / scale);
            desktop.Place([screen]);
            if (!window.IsVisible)
            {
                window.Show();
            }

            desktop.Attach();
            desktop.Place([screen]);
        }
    }

    private async Task SyncAsync()
    {
        if (_disposed || !_mixed || _syncing || _slices.Count == 0)
        {
            return;
        }

        _syncing = true;
        try
        {
            var destination = _host.LastNavigationDestination;
            var paused = _host.DesiredPaused;
            var brightness = _host.DesiredBrightness;
            var suspended = _host.PlaybackSuspended;
            double? position = null;
            if (!suspended)
            {
                var sample = await _host.TryReadPositionAsync();
                position = sample?.CurrentSeconds;
            }

            foreach (var slice in _slices.ToArray())
            {
                await slice.Window.SetSuspendedAsync(suspended);
                if (suspended)
                {
                    continue;
                }

                await slice.Window.ShowDestinationAsync(destination, paused, brightness);
                if (position is double seconds)
                {
                    await slice.Window.SeekTowardAsync(seconds, paused);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice sync skipped: " + ex.Message);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ClearSlices()
    {
        foreach (var slice in _slices)
        {
            slice.Desktop.Dispose();
            slice.Window.CloseSlice();
        }

        _slices.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sync.Stop();
        ClearSlices();
    }
}
