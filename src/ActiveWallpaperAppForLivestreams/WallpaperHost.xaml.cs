using System.Windows;
using System.Windows.Interop;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams;

public partial class WallpaperHost : Window
{
    private bool _webViewReady;
    private bool _disposed;
    private bool _desiredMuted = true;
    private bool _desiredPaused;
    private string? _lastNavigatedUrl;

    public WallpaperHost()
    {
        ShowActivated = false;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Closed += (_, _) => _ = DisposeWebViewAsync();
    }

    public string? LastNavigatedUrl => _lastNavigatedUrl;

    public event EventHandler? NavigationSettled;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Soften activation further once HWND exists.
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

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            await WebView.EnsureCoreWebView2Async(env);

            var settings = WebView.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            settings.AreHostObjectsAllowed = false;

            WebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
            WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            WebView.CoreWebView2.ProcessFailed += (_, args) =>
                AppLog.Error($"WebView2 process failed: {args.ProcessFailedKind}");

            _webViewReady = true;
            AppLog.Info("WebView2 initialized.");
        }
        catch (Exception ex)
        {
            AppLog.Error("WebView2 failed to initialize. Install the Evergreen WebView2 Runtime.", ex);
            throw;
        }
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            AppLog.Warn($"WebView2 navigation failed: status={e.WebErrorStatus}");
            return;
        }

        AppLog.Info("WebView2 navigation completed; applying mute/pause preferences.");
        try
        {
            await SetMutedAsync(_desiredMuted);
            if (_desiredPaused)
            {
                await SetPausedAsync(true);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed applying mute/pause after navigation.", ex);
        }

        NavigationSettled?.Invoke(this, EventArgs.Empty);
    }

    public async Task NavigateAsync(string url, bool muted, bool paused, bool force = false)
    {
        await EnsureWebViewAsync();
        _desiredMuted = muted;
        _desiredPaused = paused;

        var core = WebView.CoreWebView2
                   ?? throw new InvalidOperationException("WebView2 core is not initialized.");

        if (!force && string.Equals(_lastNavigatedUrl, url, StringComparison.OrdinalIgnoreCase))
        {
            AppLog.Info("Skip navigate — URL unchanged; re-applying mute/pause scripts.");
            await SetMutedAsync(muted);
            await SetPausedAsync(paused);
            return;
        }

        AppLog.Info($"Navigating WebView2 to {url}");
        _lastNavigatedUrl = url;
        core.Navigate(url);
    }

    public async Task ReloadAsync()
    {
        await EnsureWebViewAsync();
        AppLog.Info("Reloading WebView2.");
        WebView.CoreWebView2.Reload();
    }

    public async Task SetMutedAsync(bool muted)
    {
        _desiredMuted = muted;
        await EnsureWebViewAsync();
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
        _desiredPaused = paused;
        await EnsureWebViewAsync();
        // Best-effort only — YouTube embed DOM/player APIs vary; mute/reload remain authoritative.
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
        try
        {
            await EnsureWebViewAsync();
            var ok = await WebView.CoreWebView2.TrySuspendAsync();
            AppLog.Info($"WebView2 TrySuspendAsync => {ok}");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 suspend failed: {ex.Message}");
        }
    }

    public async Task ResumeAsync()
    {
        try
        {
            await EnsureWebViewAsync();
            WebView.CoreWebView2.Resume();
            AppLog.Info("WebView2 resumed.");
            await SetMutedAsync(_desiredMuted);
            if (_desiredPaused)
            {
                await SetPausedAsync(true);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 resume failed: {ex.Message}");
        }
    }

    public async Task DisposeWebViewAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_webViewReady && WebView.CoreWebView2 is not null)
            {
                WebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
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
            AppLog.Info("WebView2 disposed.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 dispose warning: {ex.Message}");
        }

        await Task.CompletedTask;
    }
}
