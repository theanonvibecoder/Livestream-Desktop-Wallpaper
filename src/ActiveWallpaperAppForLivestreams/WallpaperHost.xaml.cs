using System.Windows;
using System.Windows.Interop;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams;

public partial class WallpaperHost : Window
{
    private readonly object _gate = new();
    private bool _webViewReady;
    private bool _disposed;
    private bool _desiredMuted = true;
    private bool _desiredPaused;
    private string? _lastNavigatedUrl;
    private int _navigationGeneration;
    private CoreWebView2Environment? _environment;

    public WallpaperHost()
    {
        ShowActivated = false;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            AppLog.Info($"WallpaperHost HWND ready: 0x{hwnd.ToInt64():X}");
        }
    }

    public async Task EnsureWebViewAsync()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(WallpaperHost));
        }

        if (_webViewReady)
        {
            return;
        }

        try
        {
            var userData = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ActiveWallpaperAppForLivestreams",
                "WebView2");
            System.IO.Directory.CreateDirectory(userData);

            _environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            await WebView.EnsureCoreWebView2Async(_environment);

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(WallpaperHost));
            }

            var core = WebView.CoreWebView2
                       ?? throw new InvalidOperationException("WebView2 core missing after init.");

            var settings = core.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.IsReputationCheckingRequired = true;

            core.NavigationCompleted -= OnNavigationCompleted;
            core.NavigationCompleted += OnNavigationCompleted;
            core.NavigationStarting -= OnNavigationStarting;
            core.NavigationStarting += OnNavigationStarting;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.NewWindowRequested += OnNewWindowRequested;
            core.ProcessFailed += (_, args) =>
                AppLog.Error($"WebView2 process failed: {args.ProcessFailedKind}");

            _webViewReady = true;
            AppLog.Info("WebView2 initialized (navigation allowlist + new-window blocked).");
        }
        catch (ObjectDisposedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("WebView2 failed to initialize. Install the Evergreen WebView2 Runtime.", ex);
            throw;
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (_disposed)
        {
            e.Cancel = true;
            return;
        }

        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(e.Uri))
        {
            AppLog.Warn($"Blocked WebView2 navigation to disallowed URI: {e.Uri}");
            e.Cancel = true;
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Never open popups/external windows from wallpaper WebView.
        e.Handled = true;
        AppLog.Warn($"Blocked WebView2 new window: {e.Uri}");
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        int generation;
        bool muted;
        bool paused;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            generation = _navigationGeneration;
            muted = _desiredMuted;
            paused = _desiredPaused;
        }

        if (!e.IsSuccess)
        {
            AppLog.Warn($"WebView2 navigation failed: status={e.WebErrorStatus}");
            return;
        }

        // Ignore completions from superseded navigations.
        lock (_gate)
        {
            if (_disposed || generation != _navigationGeneration)
            {
                return;
            }
        }

        AppLog.Info("WebView2 navigation completed; applying mute/pause preferences.");
        try
        {
            await SetMutedAsync(muted);
            if (paused)
            {
                await SetPausedAsync(true);
            }
        }
        catch (ObjectDisposedException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed applying mute/pause after navigation.", ex);
        }
    }

    public async Task NavigateAsync(string url, bool muted, bool paused, bool force = false)
    {
        if (_disposed)
        {
            return;
        }

        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(url))
        {
            throw new InvalidOperationException($"Refusing to navigate WebView2 to disallowed URL: {url}");
        }

        await EnsureWebViewAsync();

        CoreWebView2 core;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _desiredMuted = muted;
            _desiredPaused = paused;
            core = WebView.CoreWebView2
                   ?? throw new InvalidOperationException("WebView2 core is not initialized.");

            if (!force && string.Equals(_lastNavigatedUrl, url, StringComparison.OrdinalIgnoreCase))
            {
                // Fall through outside lock to scripts.
            }
            else
            {
                _navigationGeneration++;
                _lastNavigatedUrl = url;
                AppLog.Info($"Navigating WebView2 to {url}");
                core.Navigate(url);
                return;
            }
        }

        AppLog.Info("Skip navigate — URL unchanged; re-applying mute/pause scripts.");
        await SetMutedAsync(muted);
        await SetPausedAsync(paused);
    }

    public async Task SetMutedAsync(bool muted)
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            _desiredMuted = muted;
        }

        await EnsureWebViewAsync();
        if (_disposed || WebView.CoreWebView2 is null)
        {
            return;
        }

        var js = muted
            ? """
              (function(){
                try {
                  document.querySelectorAll('video').forEach(el => { el.muted = true; el.volume = 0; });
                  try { window.postMessage({event:'command', func:'mute', args:[]}, '*'); } catch (_) {}
                  return 'muted';
                } catch (e) { return 'error:' + e; }
              })();
              """
            : """
              (function(){
                try {
                  document.querySelectorAll('video').forEach(el => { el.muted = false; });
                  try { window.postMessage({event:'command', func:'unMute', args:[]}, '*'); } catch (_) {}
                  return 'unmuted';
                } catch (e) { return 'error:' + e; }
              })();
              """;
        var result = await WebView.CoreWebView2.ExecuteScriptAsync(js);
        AppLog.Info($"Mute script result: {result}");
    }

    public async Task SetPausedAsync(bool paused)
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            _desiredPaused = paused;
        }

        await EnsureWebViewAsync();
        if (_disposed || WebView.CoreWebView2 is null)
        {
            return;
        }

        var js = paused
            ? """
              (function(){
                try {
                  document.querySelectorAll('video').forEach(el => { try { el.pause(); } catch(_){} });
                  try { window.postMessage({event:'command', func:'pauseVideo', args:[]}, '*'); } catch (_) {}
                  return 'paused';
                } catch (e) { return 'error:' + e; }
              })();
              """
            : """
              (function(){
                try {
                  document.querySelectorAll('video').forEach(el => { try { el.play(); } catch(_){} });
                  try { window.postMessage({event:'command', func:'playVideo', args:[]}, '*'); } catch (_) {}
                  return 'resumed';
                } catch (e) { return 'error:' + e; }
              })();
              """;
        var result = await WebView.CoreWebView2.ExecuteScriptAsync(js);
        AppLog.Info($"Pause script result (best-effort): {result}");
    }

    public async Task TrySuspendAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await EnsureWebViewAsync();
            if (_disposed || WebView.CoreWebView2 is null)
            {
                return;
            }

            var ok = await WebView.CoreWebView2.TrySuspendAsync();
            AppLog.Info($"WebView2 TrySuspendAsync => {ok}");
        }
        catch (ObjectDisposedException)
        {
            // ignore
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 suspend failed: {ex.Message}");
        }
    }

    public async Task ResumeAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await EnsureWebViewAsync();
            if (_disposed || WebView.CoreWebView2 is null)
            {
                return;
            }

            WebView.CoreWebView2.Resume();
            AppLog.Info("WebView2 resumed.");
            bool muted;
            bool paused;
            lock (_gate)
            {
                muted = _desiredMuted;
                paused = _desiredPaused;
            }

            await SetMutedAsync(muted);
            if (paused)
            {
                await SetPausedAsync(true);
            }
        }
        catch (ObjectDisposedException)
        {
            // ignore
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 resume failed: {ex.Message}");
        }
    }

    public Task DisposeWebViewAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return Task.CompletedTask;
            }

            _disposed = true;
            _navigationGeneration++;
        }

        try
        {
            if (_webViewReady && WebView.CoreWebView2 is not null)
            {
                WebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                WebView.CoreWebView2.NavigationStarting -= OnNavigationStarting;
                WebView.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
                try
                {
                    WebView.CoreWebView2.Navigate("about:blank");
                }
                catch
                {
                    // ignore
                }
            }

            WebView.Dispose();
            _webViewReady = false;
            AppLog.Info("WebView2 disposed.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 dispose warning: {ex.Message}");
        }

        return Task.CompletedTask;
    }
}
