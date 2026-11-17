using System.Windows;
using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Win32;

namespace ActiveWallpaperAppForLivestreams;

public partial class App : System.Windows.Application
{
    private SettingsService? _settingsService;
    private StreamCatalogService? _catalogService;
    private AppSettings _settings = new();
    private WallpaperHost? _host;
    private DesktopWallpaper? _desktop;
    private TrayIconService? _tray;
    private string? _channelIdHint;
    private bool _quitting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Error("Unhandled UI exception.", args.Exception);
            args.Handled = true;
        };

        try
        {
            _settingsService = new SettingsService();
            _catalogService = new StreamCatalogService();
            _settings = _settingsService.Load();
            // First-run: force muted default when nothing was persisted yet.
            if (!_settingsService.HadPersistedSettings)
            {
                _settings.Muted = true;
                _settings.Paused = false;
            }

            var startupUrl = _catalogService.ResolveStartupUrl(_settings, out var matched);
            _settings.LastUrl = startupUrl;
            if (matched is not null)
            {
                _settings.SelectedStreamId = matched.Id;
                _channelIdHint = matched.ChannelId;
            }
            else if (!string.IsNullOrWhiteSpace(_settings.SelectedStreamId))
            {
                // Stale id — clear so catalog checks don't lie.
                AppLog.Warn($"Saved stream id '{_settings.SelectedStreamId}' not in catalog; keeping LastUrl.");
                _settings.SelectedStreamId = null;
                _channelIdHint = null;
            }

            _settingsService.Save(_settings);

            _host = new WallpaperHost
            {
                ShowActivated = false
            };
            _host.Show();

            _desktop = new DesktopWallpaper(_host);
            var attached = _desktop.Attach();
            AppLog.Info(attached
                ? "Wallpaper window attached behind desktop icons."
                : "Wallpaper window running without WorkerW attachment (see log).");

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            _tray = new TrayIconService();
            _tray.UpdateMuteState(_settings.Muted);
            _tray.UpdatePauseState(_settings.Paused);
            _tray.RebuildCatalogMenu(_catalogService.FamilyFriendlyCategories, _settings.SelectedStreamId);
            _tray.SetUrlRequested += (_, _) => Dispatcher.Invoke(ShowSetUrlDialog);
            _tray.PickStreamRequested += (_, _) => Dispatcher.Invoke(ShowCatalogPicker);
            _tray.CatalogStreamSelected += (_, stream) => Dispatcher.Invoke(() => _ = ApplyCatalogStreamAsync(stream));
            _tray.MuteToggled += (_, _) => Dispatcher.Invoke(() => _ = ToggleMuteAsync());
            _tray.PauseToggled += (_, _) => Dispatcher.Invoke(() => _ = TogglePauseAsync());
            _tray.ReloadRequested += (_, _) => Dispatcher.Invoke(() => _ = ReloadAsync());
            _tray.QuitRequested += (_, _) => Dispatcher.Invoke(Quit);

            await NavigateCurrentAsync(force: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup failed.", ex);
            _tray?.ShowInfo(
                "Active Wallpaper",
                "Startup failed. Check %AppData%\\ActiveWallpaperAppForLivestreams\\app.log. WebView2 Runtime may be missing.");
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() => _desktop?.EnsureAttached("display-change"));
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect)
            {
                AppLog.Info($"Session {e.Reason}: suspending WebView2.");
                await _host.TrySuspendAsync();
            }
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect)
            {
                AppLog.Info($"Session {e.Reason}: resuming WebView2.");
                await _host.ResumeAsync();
                _desktop?.EnsureAttached("session-unlock");
            }
        });
    }

    private async Task NavigateCurrentAsync(bool force = false)
    {
        if (_host is null || _settingsService is null || _quitting)
        {
            return;
        }

        var url = string.IsNullOrWhiteSpace(_settings.LastUrl)
            ? StreamCatalogService.DefaultLiveUrl
            : _settings.LastUrl!;

        if (!YouTubeUrlHelper.TryResolve(url, _settings.Muted, _channelIdHint, out var target, out var error))
        {
            AppLog.Warn($"Invalid current URL ({error}); falling back to default Dust Ups Texas live.");
            var fallback = _catalogService?.GetDefaultStream();
            url = fallback?.Url ?? StreamCatalogService.DefaultLiveUrl;
            _settings.LastUrl = url;
            _settings.SelectedStreamId = fallback?.Id;
            _channelIdHint = fallback?.ChannelId;
            _settingsService.Save(_settings);
            if (!YouTubeUrlHelper.TryResolve(url, _settings.Muted, _channelIdHint, out target, out error))
            {
                AppLog.Error($"Default URL also failed to resolve: {error}");
                throw new InvalidOperationException(error);
            }
        }

        AppLog.Info($"Resolved playback target kind={target.Kind}, officialEmbed={target.IsOfficialEmbed}");
        await _host.NavigateAsync(target.Url, _settings.Muted, _settings.Paused, force);
    }

    private void ShowSetUrlDialog()
    {
        if (_quitting)
        {
            return;
        }

        var dialog = new SetUrlDialog(_settings.LastUrl)
        {
            Owner = null,
            ShowActivated = true,
            Topmost = true
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.ConfirmedUrl))
        {
            return;
        }

        _settings.LastUrl = dialog.ConfirmedUrl.Trim();
        var match = _catalogService?.FindByUrl(_settings.LastUrl);
        _settings.SelectedStreamId = match?.Id;
        _channelIdHint = match?.ChannelId;
        _settings.Paused = false;
        _settingsService?.Save(_settings);
        _tray?.RebuildCatalogMenu(_catalogService!.FamilyFriendlyCategories, _settings.SelectedStreamId);
        _tray?.UpdatePauseState(false);
        _ = NavigateCurrentAsync(force: true);
    }

    private void ShowCatalogPicker()
    {
        if (_catalogService is null || _quitting)
        {
            return;
        }

        var dialog = new CatalogPickerDialog(_catalogService.FamilyFriendlyCategories, _settings.SelectedStreamId)
        {
            ShowActivated = true,
            Topmost = true
        };

        if (dialog.ShowDialog() == true && dialog.SelectedStream is not null)
        {
            _ = ApplyCatalogStreamAsync(dialog.SelectedStream);
        }
    }

    private async Task ApplyCatalogStreamAsync(CatalogStream stream)
    {
        if (_quitting)
        {
            return;
        }

        _settings.LastUrl = stream.Url;
        _settings.SelectedStreamId = stream.Id;
        _channelIdHint = stream.ChannelId;
        _settings.Paused = false;
        _settingsService?.Save(_settings);
        _tray?.RebuildCatalogMenu(_catalogService!.FamilyFriendlyCategories, stream.Id);
        _tray?.UpdatePauseState(false);
        await NavigateCurrentAsync(force: true);
        _tray?.ShowInfo("Active Wallpaper", $"Now playing: {stream.Name}");
    }

    private async Task ToggleMuteAsync()
    {
        if (_quitting)
        {
            return;
        }

        _settings.Muted = !_settings.Muted;
        _settingsService?.Save(_settings);
        _tray?.UpdateMuteState(_settings.Muted);

        // Rebuild embed URL mute= param (authoritative for official embeds), then DOM script as backup.
        await NavigateCurrentAsync(force: true);
    }

    private async Task TogglePauseAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        _settings.Paused = !_settings.Paused;
        _settingsService?.Save(_settings);
        _tray?.UpdatePauseState(_settings.Paused);
        await _host.SetPausedAsync(_settings.Paused);
    }

    private async Task ReloadAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        // Prefer a full re-resolve so mute query stays correct after long sessions.
        await NavigateCurrentAsync(force: true);
    }

    private async void Quit()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        AppLog.Info("Quit requested — tearing down.");

        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }
        catch
        {
            // ignore
        }

        try
        {
            _settingsService?.Save(_settings);
        }
        catch
        {
            // ignore
        }

        try
        {
            _desktop?.Dispose();
            _desktop = null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Desktop detach on quit: {ex.Message}");
        }

        try
        {
            if (_host is not null)
            {
                await _host.DisposeWebViewAsync();
                _host.Close();
                _host = null;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Host close on quit: {ex.Message}");
        }

        try
        {
            _tray?.Dispose();
            _tray = null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray dispose on quit: {ex.Message}");
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }
        catch
        {
            // ignore
        }

        _desktop?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
