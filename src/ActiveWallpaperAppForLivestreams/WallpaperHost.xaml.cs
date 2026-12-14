using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams;

public partial class WallpaperHost : Window
{
    private readonly object _gate = new();
    private Task? _initTask;
    private bool _webViewReady;
    private bool _disposed;
    private bool _desiredMuted = true;
    private bool _desiredPaused;
    private int _desiredVolume = 100;
    private int _desiredBrightness = 100;
    private string? _lastNavigatedUrl;
    private int _navigationGeneration;
    private EventHandler<CoreWebView2ProcessFailedEventArgs>? _processFailedHandler;
    private int _processFailureCount;
    private int _consecutiveNavFailures;
    private CancellationTokenSource? _failureResetCts;

    /// <summary>
    /// A playback crash often happens after NavigationCompleted. Clearing the cap on that completion
    /// lets a crash loop reload forever. Wait until playback has stayed up.
    /// </summary>
    internal static readonly TimeSpan ProcessFailureStabilityWindow = TimeSpan.FromSeconds(45);

    /// <summary>0 = none, 1 = reload in place, 2 = recreate the control. Never downgraded.</summary>
    private int _pendingRecovery;
    private int _playerEpoch;
    private int _volumeGeneration;
    private readonly CoalescedApply _volumeApply = new();
    private int _loadingId;
    private bool _loadingOverlayActive;
    private readonly SemaphoreSlim _playerApply = new(1, 1);
    private bool _webviewSuspended;
    private string? _deferredUrl;
    private string? _deferredUnavailableMessage;
    private string? _deferredUnavailableDetail;
    private string? _deferredLoadingMessage;
    private int? _deferredLoadingPercent;
    private string? _embedUnavailableMessage;
    private bool _embedUnavailableOverride;
    private bool _deferredForce;
    private bool _deferredResetBudget;
    private System.Windows.Controls.Image? _heldPicture;
    private bool _holdingPicture;
    private bool _heldForThisNavigation;

    /// <summary>Raised on the UI thread after a WebView2 process failure; App should recover under the nav lock.</summary>
    public event EventHandler? WebViewNeedsReload;

    /// <summary>The embed document is up. The picture itself may still be buffering.</summary>
    public event EventHandler? PictureWaitStarted;

    /// <summary>Raised once per failed navigation generation so App can force a single reload.</summary>
    public event EventHandler? NavigationFailedNeedsRetry;

    public WallpaperHost()
    {
        ShowActivated = false;
        InitializeComponent();
        Title = AppVersion.ProductName;
        ConfigureWebViewCreation(WebView);
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            AppLog.Info($"WallpaperHost HWND ready: 0x{hwnd.ToInt64():X}");
            AvoidStealingActivation(hwnd);
        }
    }

    /// <summary>Best-effort: clear WPF/WebView focus and nudge activation back to the desktop shell.</summary>
    public void YieldFocusToDesktop()
    {
        try
        {
            Keyboard.ClearFocus();
        }
        catch
        {
            // ignore
        }

        try
        {
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                SetForegroundWindow(progman);
            }
        }
        catch
        {
            // ignore
        }
    }

    private static void AvoidStealingActivation(IntPtr hwnd)
    {
        try
        {
            const int gwlExStyle = -20;
            const int wsExNoActivate = 0x08000000;
            const int wsExToolWindow = 0x00000080;
            var ex = GetWindowLong(hwnd, gwlExStyle);
            _ = SetWindowLong(hwnd, gwlExStyle, ex | wsExNoActivate | wsExToolWindow);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not apply non-activating styles on host: {ex.Message}");
        }
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static int GetWindowLong(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8
            ? unchecked((int)GetWindowLongPtr64(hWnd, nIndex).ToInt64())
            : GetWindowLong32(hWnd, nIndex);

    private static int SetWindowLong(IntPtr hWnd, int nIndex, int value) =>
        IntPtr.Size == 8
            ? unchecked((int)SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value)).ToInt64())
            : SetWindowLong32(hWnd, nIndex, value);

    public Task EnsureWebViewAsync()
    {
        if (_disposed)
        {
            return Task.FromException(new ObjectDisposedException(nameof(WallpaperHost)));
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return Task.FromException(new ObjectDisposedException(nameof(WallpaperHost)));
            }

            if (_webViewReady)
            {
                return Task.CompletedTask;
            }

            _initTask ??= InitializeWebViewCoreAsync();
            return _initTask;
        }
    }

    private async Task InitializeWebViewCoreAsync()
    {
        try
        {
            var userData = WebViewUserDataFolder();
            System.IO.Directory.CreateDirectory(userData);

            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userData,
                options: CreateWebViewEnvironmentOptions());
            await WebView.EnsureCoreWebView2Async(environment);

            lock (_gate)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(WallpaperHost));
                }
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
            // Default script dialogs are modal. This window sits behind the desktop, so nobody can dismiss them.
            settings.AreDefaultScriptDialogsEnabled = false;

            // YouTube rebuilds the <video> element without a navigation and reapplies mute= / autoplay= from the URL.
            await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildPlayerKeepAliveScript());

            InstallPlayerShell(core);
            AttachCoreGuards(core);

            bool muted;
            lock (_gate)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(WallpaperHost));
                }

                _webViewReady = true;
                muted = _desiredMuted;
            }

            ApplyOutputMute(muted);
            AppLog.Info("WebView2 initialized (navigation allowlist, prompts denied, new windows blocked).");
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            lock (_gate)
            {
                _initTask = null;
            }

            AppLog.Error("WebView2 failed to initialize. Install the Evergreen WebView2 Runtime.", ex);
            throw;
        }
    }

    private void AttachCoreGuards(CoreWebView2 core)
    {
        core.NavigationCompleted -= OnNavigationCompleted;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NavigationStarting -= OnNavigationStarting;
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested -= OnNewWindowRequested;
        core.NewWindowRequested += OnNewWindowRequested;
        core.PermissionRequested -= OnPermissionRequested;
        core.PermissionRequested += OnPermissionRequested;
        core.ScriptDialogOpening -= OnScriptDialogOpening;
        core.ScriptDialogOpening += OnScriptDialogOpening;
        core.DownloadStarting -= OnDownloadStarting;
        core.DownloadStarting += OnDownloadStarting;
        core.BasicAuthenticationRequested -= OnBasicAuthenticationRequested;
        core.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
        core.ClientCertificateRequested -= OnClientCertificateRequested;
        core.ClientCertificateRequested += OnClientCertificateRequested;
        core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        core.SaveAsUIShowing -= OnSaveAsUIShowing;
        core.SaveAsUIShowing += OnSaveAsUIShowing;
        core.FrameNavigationStarting -= OnFrameNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;

        _processFailedHandler ??= OnWebViewProcessFailed;
        core.ProcessFailed -= _processFailedHandler;
        core.ProcessFailed += _processFailedHandler;
    }

    private void DetachCoreGuards(CoreWebView2 core)
    {
        core.NavigationCompleted -= OnNavigationCompleted;
        core.NavigationStarting -= OnNavigationStarting;
        core.NewWindowRequested -= OnNewWindowRequested;
        core.PermissionRequested -= OnPermissionRequested;
        core.ScriptDialogOpening -= OnScriptDialogOpening;
        core.DownloadStarting -= OnDownloadStarting;
        core.BasicAuthenticationRequested -= OnBasicAuthenticationRequested;
        core.ClientCertificateRequested -= OnClientCertificateRequested;
        core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
        core.SaveAsUIShowing -= OnSaveAsUIShowing;
        core.FrameNavigationStarting -= OnFrameNavigationStarting;
        if (_processFailedHandler is not null)
        {
            core.ProcessFailed -= _processFailedHandler;
        }
    }

    /// <summary>
    /// Alert must be acknowledged or the script stays blocked. Beforeunload must be accepted or a
    /// stream change never leaves the page. Confirm and prompt are cancelled.
    /// </summary>
    internal static bool ShouldAcceptScriptDialog(CoreWebView2ScriptDialogKind kind) =>
        kind is CoreWebView2ScriptDialogKind.Alert or CoreWebView2ScriptDialogKind.Beforeunload;

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // Default is "prompt". The prompt is parented to a window the user cannot click.
        e.State = CoreWebView2PermissionState.Deny;
        AppLog.Info($"Denied WebView2 permission {e.PermissionKind}.");
    }

    private static void OnScriptDialogOpening(object? sender, CoreWebView2ScriptDialogOpeningEventArgs e)
    {
        AppLog.Info($"Suppressed WebView2 script dialog {e.Kind}.");
        if (ShouldAcceptScriptDialog(e.Kind))
        {
            e.Accept();
        }
    }

    private static void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        AppLog.Warn("Cancelled a WebView2 download.");
    }

    private static void OnBasicAuthenticationRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        e.Cancel = true;
        AppLog.Warn("Cancelled a WebView2 authentication prompt.");
    }

    private static void OnClientCertificateRequested(object? sender, CoreWebView2ClientCertificateRequestedEventArgs e)
    {
        e.Cancel = true;
        AppLog.Warn("Cancelled a WebView2 client-certificate prompt.");
    }

    private static void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        // The default prompt asks to open another app. Nothing behind the desktop can answer it.
        e.Cancel = true;
        AppLog.Warn("Cancelled an external app launch from WebView2.");
    }

    private static void OnSaveAsUIShowing(object? sender, CoreWebView2SaveAsUIShowingEventArgs e)
    {
        e.Cancel = true;
        e.SuppressDefaultDialog = true;
        AppLog.Warn("Cancelled a WebView2 save dialog.");
    }

    /// <summary>
    /// Mute and pause sampled before an await must not be applied once a newer command has been recorded.
    /// </summary>
    internal static bool PlayerCommandIsCurrent(int sampledEpoch, int currentEpoch) =>
        sampledEpoch == currentEpoch;

    /// <summary>
    /// YouTube error 153 means the embed was requested with an empty Referer. A virtual-host page
    /// iframes the embed, so the browser sends that page as the Referer. Injecting the header from
    /// WebResourceRequested does not stick.
    /// </summary>
    internal static void InstallPlayerShell(CoreWebView2 core)
    {
        var directory = PlayerShellDirectory();
        System.IO.Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(directory, "player.html");
        if (!System.IO.File.Exists(path) || System.IO.File.ReadAllText(path) != PlayerShellDocument)
        {
            System.IO.File.WriteAllText(path, PlayerShellDocument);
        }

        core.SetVirtualHostNameToFolderMapping(
            YouTubeUrlHelper.PlayerShellHost,
            directory,
            CoreWebView2HostResourceAccessKind.Deny);
    }

    internal static string PlayerShellDirectory() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            "PlayerShell");

    internal const string PlayerShellDocument =
        """
        <!DOCTYPE html>
        <html>
        <head>
        <meta charset="utf-8">
        <meta name="referrer" content="strict-origin-when-cross-origin">
        <style>
        html,body{margin:0;height:100%;background:#000;overflow:hidden}
        iframe{border:0;width:100%;height:100%}
        #notice{box-sizing:border-box;min-height:100%;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:0.45em;padding:8vh 8vw;color:#f5f5f5;font-family:"Segoe UI",sans-serif;font-size:clamp(22px,3.2vw,48px);font-weight:600;line-height:1.35;text-align:center;text-wrap:balance}
        #notice .title{max-width:min(24em,84vw);overflow-wrap:break-word}
        #notice .detail{display:none;max-width:min(32em,84vw);font-size:0.72em;font-weight:500;line-height:1.4}
        #loading{position:fixed;inset:0;z-index:2;display:none;flex-direction:column;align-items:center;justify-content:center;padding:8vh 8vw;background:#000;color:#f5f5f5;font-family:"Segoe UI",sans-serif;text-align:center}
        #loading .label{display:flex;flex-direction:column;align-items:center;gap:0.2em;max-width:min(24em,84vw);font-size:clamp(22px,3.2vw,48px);font-weight:600;line-height:1.35;font-variant-numeric:tabular-nums;font-feature-settings:"tnum" 1;text-wrap:balance}
        #loading .title,#loading .status{display:block;margin:0;max-width:100%;text-align:center}
        #loading .title{text-wrap:balance;overflow-wrap:break-word}
        #loading .status{display:flex;flex-wrap:wrap;justify-content:center;align-items:baseline}
        #loading .about,#loading .pct,#loading .phase{white-space:nowrap}
        #loading .pct{display:inline-block;width:5ch;text-align:right;vertical-align:baseline;font-variant-numeric:tabular-nums;font-feature-settings:"tnum" 1}
        #loading .phase{display:inline-grid;vertical-align:baseline;text-align:left}
        #loading .phase span{grid-area:1/1}
        #loading .phase .sizer{visibility:hidden}
        #loading .bar{margin:28px auto 0;width:min(640px,70vw);height:10px;background:#333;border-radius:5px;overflow:hidden}
        #loading .fill{height:100%;width:0;background:#f5f5f5}
        </style>
        </head>
        <body>
        <iframe id="yt" allow="autoplay; encrypted-media; picture-in-picture; fullscreen" referrerpolicy="strict-origin-when-cross-origin"></iframe>
        <script>
        (function(){
          var params = new URLSearchParams(location.search);
          function hideFrame() {
            var frame = document.getElementById('yt');
            if (frame) { frame.removeAttribute('src'); frame.style.display = 'none'; }
            hideLoading();
          }
          function hideLoading() {
            window.__wallpaperPictureReady = true;
            var node = document.getElementById('loading');
            if (node) node.style.display = 'none';
            var shown = document.getElementById('yt');
            if (shown && shown.getAttribute('src')) shown.style.visibility = 'visible';
          }
          function placeLoadingText(label, text) {
            var source = text || '';
            var match = /^(.*) About (\d{1,3})% — (.*)$/.exec(source);
            if (!match) { label.textContent = source; return; }
            var title = label.querySelector('.title');
            var pct = label.querySelector('.pct');
            var phase = label.querySelector('.phase');
            if (!title || !pct || !phase) {
              label.textContent = '';
              title = document.createElement('p');
              title.className = 'title';
              var status = document.createElement('p');
              status.className = 'status';
              var about = document.createElement('span');
              about.className = 'about';
              about.textContent = 'About ';
              pct = document.createElement('span');
              pct.className = 'pct';
              phase = document.createElement('span');
              phase.className = 'phase';
              ['finding the livestream.', 'opening the player.', 'waiting for the picture.'].forEach(function(phrase) {
                var sizer = document.createElement('span');
                sizer.className = 'sizer';
                sizer.textContent = ' — ' + phrase;
                phase.appendChild(sizer);
              });
              var shownPhase = document.createElement('span');
              shownPhase.className = 'current';
              phase.appendChild(shownPhase);
              status.appendChild(about);
              status.appendChild(pct);
              status.appendChild(phase);
              label.appendChild(title);
              label.appendChild(status);
            }
            if (title.textContent !== match[1]) title.textContent = match[1];
            var shown = match[2] + '%';
            if (pct.textContent !== shown) pct.textContent = shown;
            var tail = ' — ' + match[3];
            var current = phase.querySelector('.current');
            if (current && current.textContent !== tail) current.textContent = tail;
          }
          function showLoading(text, percent) {
            if (window.__wallpaperPictureReady === true) return;
            var node = document.getElementById('loading');
            if (!node) {
              node = document.createElement('div');
              node.id = 'loading';
              node.setAttribute('role', 'status');
              node.innerHTML = '<div class="label"></div><div class="bar" aria-hidden="true"><div class="fill"></div></div>';
              document.body.appendChild(node);
            }
            node.style.display = 'flex';
            var label = node.querySelector('.label');
            if (label) placeLoadingText(label, text);
            var fill = node.querySelector('.fill');
            var pct = Number(percent);
            if (!isFinite(pct) || pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            if (fill) fill.style.width = pct + '%';
            var hidden = document.getElementById('yt');
            if (hidden) hidden.style.visibility = 'hidden';
          }
          window.wallpaperSetLoading = showLoading;
          window.wallpaperClearLoading = hideLoading;
          var unavailableDetail = params.get('detail') || '';
          function showNotice(text, detail) {
            if (!text) return;
            var node = document.getElementById('notice');
            if (!node) {
              node = document.createElement('div');
              node.id = 'notice';
              node.innerHTML = '<div class="title"></div><div class="detail"></div>';
              document.body.appendChild(node);
            }
            var title = node.querySelector('.title');
            var extra = node.querySelector('.detail');
            if (title) title.textContent = text;
            else node.textContent = text;
            if (extra) {
              extra.textContent = detail || '';
              extra.style.display = detail ? 'block' : 'none';
            }
            hideFrame();
          }
          window.wallpaperSetNoticeDetail = function(detail) {
            unavailableDetail = detail || '';
            var extra = document.querySelector('#notice .detail');
            if (!extra) return;
            extra.textContent = unavailableDetail;
            extra.style.display = unavailableDetail ? 'block' : 'none';
          };
          var notice = params.get('notice') || '';
          if (notice) { showNotice(notice, unavailableDetail); return; }
          var unavailable = params.get('unavailable') || '';
          window.wallpaperSetUnavailable = function(text, detail) {
            unavailable = text || '';
            if (arguments.length > 1) unavailableDetail = detail || '';
          };
          if (params.get('loading') === '1') {
            var initial = params.get('loadtext') || '';
            var initialPct = Number(params.get('loadpct'));
            if (!initial) {
              var name = params.get('name') || '';
              initial = name ? 'Loading "' + name + '".' : 'Loading the livestream.';
            }
            if (!isFinite(initialPct)) initialPct = 8;
            showLoading(initial, initialPct);
          }
          window.addEventListener('message', function(ev) {
            var host = '';
            try { host = new URL(ev.origin).hostname.toLowerCase(); } catch (e) { return; }
            var youtube = host === 'www.youtube.com' || host === 'youtube.com'
              || host === 'www.youtube-nocookie.com' || host === 'youtube-nocookie.com'
              || host.endsWith('.youtube.com') || host.endsWith('.youtube-nocookie.com');
            if (!youtube) return;
            var data = ev.data;
            if (typeof data === 'string') { try { data = JSON.parse(data); } catch (e) { return; } }
            if (!data) return;
            if (data.event === 'wallpaper-position') {
              var current = Number(data.current);
              var duration = Number(data.duration);
              var ready = Number(data.ready);
              var width = Number(data.width);
              window.__wallpaperPosition = {
                current: isFinite(current) && current >= 0 ? current : null,
                duration: isFinite(duration) && duration > 0 && duration <= 172800 ? duration : null
              };
              if ((isFinite(width) && width > 0 && ready >= 2) || (isFinite(current) && current > 0.25)) {
                hideLoading();
              }
              return;
            }
            if (data.event !== 'onError') return;
            var code = Number(data.info);
            if (code === 100 || code === 101 || code === 150) {
              if (unavailable) showNotice(unavailable, unavailableDetail);
              else hideFrame();
            }
          });
          var src = params.get('src') || '';
          if (!src) {
            if (params.get('loading') === '1') {
              var empty = document.getElementById('yt');
              if (empty) { empty.removeAttribute('src'); empty.style.display = 'none'; }
            } else {
              hideFrame();
            }
            return;
          }
          var url;
          try { url = new URL(src); } catch (e) { hideFrame(); return; }
          var frameHost = url.hostname.toLowerCase();
          var frameYouTube = frameHost === 'www.youtube.com' || frameHost === 'youtube.com'
            || frameHost === 'www.youtube-nocookie.com' || frameHost === 'youtube-nocookie.com'
            || frameHost.endsWith('.youtube.com') || frameHost.endsWith('.youtube-nocookie.com');
          if (url.protocol !== 'https:' || !frameYouTube || url.pathname.indexOf('/embed/') !== 0) { hideFrame(); return; }
          document.getElementById('yt').src = url.toString();
        })();
        </script>
        </body>
        </html>
        """;

    internal static void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(e.Uri, childFrame: true))
        {
            AppLog.Warn($"Blocked WebView2 frame navigation to {YouTubeUrlHelper.HostForLog(e.Uri)}.");
            e.Cancel = true;
            return;
        }

        var ancestor = YouTubeUrlHelper.EmbedFrameAncestor(e.Uri);
        if (ancestor is not null)
        {
            e.AdditionalAllowedFrameAncestors = ancestor;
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
            AppLog.Warn($"Blocked WebView2 navigation to {YouTubeUrlHelper.HostForLog(e.Uri)}.");
            e.Cancel = true;
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        AppLog.Warn($"Blocked WebView2 new window on {YouTubeUrlHelper.HostForLog(e.Uri)}.");
    }

    private void OnWebViewProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        var kind = args.ProcessFailedKind;
        if (!ShouldRecoverAfterProcessFailure(kind))
        {
            AppLog.Info($"WebView2 process event left to the runtime: {kind}");
            return;
        }

        AppLog.Error($"WebView2 process failed: {kind}");

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
            {
                return;
            }

            // A crash means playback was not stable. Do this before taking the cap lock so a
            // timer that already passed the delay still observes the cancel inside the lock.
            CancelProcessFailureReset();
            lock (_gate)
            {
                _processFailureCount++;
                if (_processFailureCount > 3)
                {
                    AppLog.Error("WebView2 process failed repeatedly; giving up automatic recovery.");
                    return;
                }
            }

            if (_disposed)
            {
                return;
            }

            // Record only when this failure will actually be recovered, so a give-up cannot
            // leave a stale recreate request for the next signal.
            NotePendingRecovery(kind);
            AppLog.Warn("Signaling App to recover WebView2 under nav lock.");
            WebViewNeedsReload?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>Recreate the WebView2 control after a process failure. Caller must serialize with navigation.</summary>
    public async Task RecoverAfterProcessFailureAsync()
    {
        if (_disposed)
        {
            return;
        }

        AppLog.Warn("Recreating WebView2 control after process failure.");
        await RecreateWebViewControlAsync();
    }

    private async Task RecreateWebViewControlAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _webViewReady = false;
            _initTask = null;
            _lastNavigatedUrl = null;
            _navigationGeneration++;
        }

        try
        {
            if (WebView.CoreWebView2 is not null)
            {
                DetachCoreGuards(WebView.CoreWebView2);
            }
        }
        catch
        {
            // Core may already be dead.
        }

        if (_disposed)
        {
            return;
        }

        var parent = WebView.Parent as System.Windows.Controls.Panel
                     ?? throw new InvalidOperationException("WebView2 parent panel missing.");
        var index = parent.Children.IndexOf(WebView);
        parent.Children.Remove(WebView);
        try
        {
            WebView.Dispose();
        }
        catch
        {
            // ignore
        }

        if (_disposed)
        {
            return;
        }

        WebView = new Microsoft.Web.WebView2.Wpf.WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.Black,
            Focusable = false
        };
        ConfigureWebViewCreation(WebView);
        System.Windows.Automation.AutomationProperties.SetName(WebView, "Wallpaper video surface");
        if (index >= 0)
        {
            parent.Children.Insert(index, WebView);
        }
        else
        {
            parent.Children.Add(WebView);
        }

        await EnsureWebViewAsync();
    }

    /// <summary>
    /// Redirects and superseded navigations report as aborted or canceled even when the next load succeeds.
    /// Retrying those reloads a stream that is already playing.
    /// </summary>
    internal static bool ShouldRetryAfterNavigationError(CoreWebView2WebErrorStatus status) =>
        status is not (
            CoreWebView2WebErrorStatus.ConnectionAborted
            or CoreWebView2WebErrorStatus.OperationCanceled);

    /// <summary>
    /// Browser arguments for a window that sits behind the desktop.
    /// Muted autoplay still needs an explicit policy, and Chromium's occlusion tracker
    /// treats a WorkerW child as covered and throttles or pauses the video.
    /// </summary>
    internal static string WebViewUserDataFolder() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            "WebView2");

    internal static CoreWebView2EnvironmentOptions CreateWebViewEnvironmentOptions() =>
        new()
        {
            AdditionalBrowserArguments =
                "--autoplay-policy=no-user-gesture-required --disable-features=CalculateNativeWinOcclusion"
        };

    /// <summary>
    /// Implicit init (setting Source) ignores a later Ensure environment. Stamp the same
    /// user-data folder and browser arguments before the control is shown or reparented.
    /// </summary>
    internal static void ConfigureWebViewCreation(Microsoft.Web.WebView2.Wpf.WebView2 webView)
    {
        var userData = WebViewUserDataFolder();
        System.IO.Directory.CreateDirectory(userData);
        webView.CreationProperties = new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
        {
            UserDataFolder = userData,
            AdditionalBrowserArguments = CreateWebViewEnvironmentOptions().AdditionalBrowserArguments
        };
    }

    /// <summary>
    /// The browser process exiting leaves the control unusable. Renderer exits can reload on the same control.
    /// A second environment on the same user-data folder fails while the browser process is still alive.
    /// </summary>
    internal static bool ShouldRecreateAfterProcessFailure(CoreWebView2ProcessFailedKind kind) =>
        kind is CoreWebView2ProcessFailedKind.BrowserProcessExited;

    internal static bool ShouldReloadAfterProcessFailure(CoreWebView2ProcessFailedKind kind) =>
        kind is CoreWebView2ProcessFailedKind.RenderProcessExited
            or CoreWebView2ProcessFailedKind.FrameRenderProcessExited;

    internal static bool ShouldRecoverAfterProcessFailure(CoreWebView2ProcessFailedKind kind) =>
        ShouldRecreateAfterProcessFailure(kind) || ShouldReloadAfterProcessFailure(kind);

    private void NotePendingRecovery(CoreWebView2ProcessFailedKind kind)
    {
        var level = ShouldRecreateAfterProcessFailure(kind) ? 2 : 1;
        int current;
        do
        {
            current = Volatile.Read(ref _pendingRecovery);
            if (current >= level)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref _pendingRecovery, level, current) != current);
    }

    private void ScheduleProcessFailureBudgetReset(int generation)
    {
        CancelProcessFailureReset();
        var cts = new CancellationTokenSource();
        _failureResetCts = cts;
        _ = ClearProcessFailuresWhenStableAsync(generation, cts.Token);
    }

    private void CancelProcessFailureReset()
    {
        var cts = _failureResetCts;
        _failureResetCts = null;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // already cancelled
        }

        cts.Dispose();
    }

    private async Task ClearProcessFailuresWhenStableAsync(int generation, CancellationToken token)
    {
        try
        {
            await Task.Delay(ProcessFailureStabilityWindow, token);
            lock (_gate)
            {
                if (_disposed || token.IsCancellationRequested || generation != _navigationGeneration)
                {
                    return;
                }

                if (_processFailureCount > 0)
                {
                    AppLog.Info("WebView2 stayed up; clearing the process-failure cap.");
                }

                _processFailureCount = 0;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // Cancelled, or the CTS was disposed when a newer navigation replaced it.
        }
    }

    /// <summary>Takes the coalesced recovery request. A recreate is never downgraded to a reload.</summary>
    internal bool TryConsumeRecoveryRequest(out bool recreateControl)
    {
        var level = Interlocked.Exchange(ref _pendingRecovery, 0);
        recreateControl = level >= 2;
        return level > 0;
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        int generation;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            generation = _navigationGeneration;
        }

        if (!e.IsSuccess)
        {
            if (!ShouldRetryAfterNavigationError(e.WebErrorStatus))
            {
                AppLog.Info($"WebView2 navigation ended without retry: status={e.WebErrorStatus}");
                return;
            }

            AppLog.Warn($"WebView2 navigation failed: status={e.WebErrorStatus}");
            bool signalRetry;
            lock (_gate)
            {
                signalRetry = !_disposed
                              && generation == _navigationGeneration
                              && _consecutiveNavFailures < 1;
                if (signalRetry)
                {
                    _consecutiveNavFailures++;
                }
            }

            if (signalRetry)
            {
                NavigationFailedNeedsRetry?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        lock (_gate)
        {
            if (_disposed || generation != _navigationGeneration)
            {
                return;
            }

            _consecutiveNavFailures = 0;
        }

        ScheduleProcessFailureBudgetReset(generation);
        AppLog.Info("WebView2 navigation completed; applying mute/pause preferences.");
        string? navigatedUrl;
        lock (_gate)
        {
            navigatedUrl = _lastNavigatedUrl;
        }

        if (YouTubeUrlHelper.ShouldUsePlayerShell(navigatedUrl))
        {
            try
            {
                PictureWaitStarted?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Picture-wait handler failed: {ex.Message}");
            }
        }
        try
        {
            await ApplyPlayerCommandsAsync();
            lock (_gate)
            {
                if (_disposed || generation != _navigationGeneration)
                {
                    return;
                }
            }

            // Navigation can activate the WebView; yield focus back to the desktop.
            await Dispatcher.InvokeAsync(YieldFocusToDesktop);
            _ = ReapplyPlayerCommandsLaterAsync(generation);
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

    public int MintLoadingId()
    {
        lock (_gate)
        {
            return ++_loadingId;
        }
    }

    internal string? LastNavigationDestination { get; private set; }

    internal bool DesiredPaused
    {
        get
        {
            lock (_gate)
            {
                return _desiredPaused;
            }
        }
    }

    internal int DesiredBrightness
    {
        get
        {
            lock (_gate)
            {
                return _desiredBrightness;
            }
        }
    }

    internal bool PlaybackSuspended
    {
        get
        {
            lock (_gate)
            {
                return _webviewSuspended;
            }
        }
    }

    /// <summary>Show this screen's slice of the spanning picture, drawn at this screen's scale.</summary>
    internal void ApplyScreenSlice(Services.WallpaperScreenLayout.SliceLayout slice)
    {
        ClipToBounds = true;
        WebView.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        WebView.VerticalAlignment = System.Windows.VerticalAlignment.Top;
        WebView.Width = slice.ViewWidth;
        WebView.Height = slice.ViewHeight;
        WebView.Margin = new Thickness(slice.OffsetX, slice.OffsetY, 0, 0);
    }

    internal void ClearScreenSlice()
    {
        WebView.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        WebView.VerticalAlignment = System.Windows.VerticalAlignment.Stretch;
        WebView.Width = double.NaN;
        WebView.Height = double.NaN;
        WebView.Margin = new Thickness(0);
    }

    public async Task<bool> NavigateAsync(
        string url,
        bool muted,
        bool paused,
        bool force = false,
        bool resetFailureBudget = true,
        string? unavailableMessage = null,
        string? loadingMessage = null,
        int? loadingPercent = null,
        string? unavailableDetail = null)
    {
        if (_disposed)
        {
            return false;
        }

        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(url))
        {
            AppLog.Error($"Refusing to navigate WebView2 to {YouTubeUrlHelper.HostForLog(url)}.");
            return false;
        }

        // Opening /embed/ as the top document sends no Referer and YouTube returns error 153.
        var useShell = YouTubeUrlHelper.ShouldUsePlayerShell(url);
        var destination = useShell
            ? YouTubeUrlHelper.PlayerShellNavigationUrl(url, unavailableMessage, unavailableDetail: unavailableDetail)
            : url;
        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(destination))
        {
            AppLog.Error($"Refusing to navigate WebView2 to {YouTubeUrlHelper.HostForLog(destination)}.");
            return false;
        }

        try
        {
            await EnsureWebViewAsync();
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        var willShowLoading = YouTubeUrlHelper.ShellShowsLoading(url)
            || (useShell && loadingMessage is not null);
        var sameUrl = !force && string.Equals(_lastNavigatedUrl, url, StringComparison.OrdinalIgnoreCase);
        if (willShowLoading && !sameUrl && !_webviewSuspended)
        {
            await HoldLastPictureAsync();
        }
        else if (!willShowLoading)
        {
            ReleaseHeldPicture();
        }

        var skipNavigate = false;
        var started = false;
        lock (_gate)
        {
            if (_disposed || WebView.CoreWebView2 is null)
            {
                return false;
            }

            _desiredMuted = muted;
            _desiredPaused = paused;
            // Invalidate any mute/pause script already in flight so it cannot finish last.
            _playerEpoch++;

            // Navigate() resumes a suspended WebView. The session can still be locked after TrySuspend returns.
            if (_webviewSuspended)
            {
                _deferredUrl = url;
                _deferredUnavailableMessage = unavailableMessage;
                _deferredUnavailableDetail = unavailableDetail;
                _deferredLoadingMessage = loadingMessage;
                _deferredLoadingPercent = loadingPercent;
                _deferredForce = force;
                _deferredResetBudget = resetFailureBudget;
                // The deferred document carries the sentence. Drop a script override aimed at the old page.
                _embedUnavailableOverride = false;
                AppLog.Info("Deferring stream navigation while WebView2 is suspended.");
                return false;
            }

            if (!force && string.Equals(_lastNavigatedUrl, url, StringComparison.OrdinalIgnoreCase))
            {
                skipNavigate = true;
            }
            else
            {
                if (useShell && loadingMessage is not null && loadingPercent is int percent)
                {
                    var loadId = ++_loadingId;
                    destination = YouTubeUrlHelper.PlayerShellNavigationUrl(
                        url,
                        unavailableMessage,
                        loadingMessage,
                        percent,
                        loadId,
                        unavailableDetail);
                }
                else if (YouTubeUrlHelper.TryReadLoadingId(destination, out var existing) && existing > _loadingId)
                {
                    _loadingId = existing;
                }

                _navigationGeneration++;
                _lastNavigatedUrl = url;
                _loadingOverlayActive = YouTubeUrlHelper.ShellShowsLoading(destination);
                _embedUnavailableOverride = false;
                // Automatic retries and crash recovery must keep their streaks.
                // A successful NavigationCompleted clears both.
                if (resetFailureBudget)
                {
                    _consecutiveNavFailures = 0;
                    _processFailureCount = 0;
                }

                ApplyOutputMute(muted);
                LastNavigationDestination = destination;
                AppLog.Info($"Navigating WebView2 to {YouTubeUrlHelper.HostForLog(destination)}");
                WebView.CoreWebView2.Navigate(destination);
                started = true;
            }
        }

        if (!started && _heldForThisNavigation)
        {
            ReleaseHeldPicture();
        }

        if (skipNavigate)
        {
            AppLog.Info("Skip navigate — URL unchanged; re-applying mute/pause scripts.");
            await ApplyPlayerCommandsAsync();
        }

        return started;
    }

    private async Task ReapplyPlayerCommandsLaterAsync(int generation)
    {
        // The <video> element often appears after NavigationCompleted.
        foreach (var delayMs in new[] { 1200, 3500 })
        {
            try
            {
                await Task.Delay(delayMs);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppLog.Warn($"Delayed player command skipped: {ex.Message}");
                return;
            }

            lock (_gate)
            {
                if (_disposed || generation != _navigationGeneration)
                {
                    return;
                }
            }

            try
            {
                await ApplyPlayerCommandsAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppLog.Warn($"Delayed player command skipped: {ex.Message}");
                return;
            }
        }
    }

    /// <summary>
    /// The shell page has no video element. The same script is injected into the YouTube frame, which
    /// is the document that owns the player after YouTube rebuilds it. Play runs only when that element
    /// is already paused, so a playing stream is not restarted. The frame accepts state only from the shell.
    /// </summary>
    internal static string BuildPlayerKeepAliveScript()
    {
        var origin = YouTubeUrlHelper.PlayerShellOrigin;
        return $$"""
          (function(){
            var top = false;
            try { top = window === window.top; } catch (e) { return; }
            if (window.__wallpaperTimer) return;
            window.__wallpaperEnforce = function(){
              if (window.__wallpaperReady !== true) return 'waiting';
              var muted = window.__wallpaperMuted === true;
              var paused = window.__wallpaperPaused === true;
              var level = window.__wallpaperVolume;
              if (typeof level !== 'number' || !isFinite(level)) level = 1;
              level = Math.max(0, Math.min(1, level));
              var bright = window.__wallpaperBrightness;
              if (typeof bright !== 'number' || !isFinite(bright)) bright = 1;
              bright = Math.max(0, Math.min(1, bright));
              var muteFunc = muted ? 'mute' : 'unMute';
              document.querySelectorAll('video').forEach(function(el) {
                if (muted) { el.muted = true; el.volume = 0; }
                else { el.muted = false; el.volume = level; }
                el.style.filter = 'brightness(' + bright + ')';
                if (paused) { try { el.pause(); } catch (e) {} }
                else if (el.paused) { try { var p = el.play(); if (p && p.catch) p.catch(function(){}); } catch (e) {} }
              });
              if (!top) return muteFunc;
              var listen = JSON.stringify({event:'listening', id:'wallpaper', channel:'widget'});
              var muteMsg = JSON.stringify({event:'command', func:muteFunc, args:[]});
              var volumeMsg = JSON.stringify({event:'command', func:'setVolume', args:[Math.round(level * 100)]});
              var pauseMsg = paused ? JSON.stringify({event:'command', func:'pauseVideo', args:[]}) : null;
              var state = {event:'wallpaper-state', muted: muted, paused: paused, volume: level, brightness: bright};
              function send(win) {
                try { win.postMessage(listen, 'https://www.youtube.com'); } catch (e) {}
                try { win.postMessage(volumeMsg, 'https://www.youtube.com'); } catch (e) {}
                try { win.postMessage(muteMsg, 'https://www.youtube.com'); } catch (e) {}
                if (pauseMsg) { try { win.postMessage(pauseMsg, 'https://www.youtube.com'); } catch (e) {} }
                try { win.postMessage(state, 'https://www.youtube.com'); } catch (e) {}
                try { win.postMessage(listen, '*'); } catch (e) {}
                try { win.postMessage(volumeMsg, '*'); } catch (e) {}
                try { win.postMessage(muteMsg, '*'); } catch (e) {}
                if (pauseMsg) { try { win.postMessage(pauseMsg, '*'); } catch (e) {} }
                try { win.postMessage(state, '*'); } catch (e) {}
              }
              send(window);
              document.querySelectorAll('iframe').forEach(function(f) {
                if (f.contentWindow) send(f.contentWindow);
              });
              return muteFunc;
            };
            if (!top) {
              window.addEventListener('message', function(ev) {
                if (ev.origin !== '{{origin}}') return;
                var data = ev.data;
                if (!data) return;
                if (data.event === 'wallpaper-seek') {
                  var seconds = Number(data.seconds);
                  if (!isFinite(seconds) || seconds < 0) return;
                  document.querySelectorAll('video').forEach(function(el) {
                    try { el.currentTime = seconds; } catch (e) {}
                    if (window.__wallpaperPaused === true) { try { el.pause(); } catch (e2) {} }
                  });
                  return;
                }
                if (data.event !== 'wallpaper-state') return;
                window.__wallpaperReady = true;
                window.__wallpaperMuted = data.muted === true;
                window.__wallpaperPaused = data.paused === true;
                if (typeof data.volume === 'number' && isFinite(data.volume)) {
                  window.__wallpaperVolume = Math.max(0, Math.min(1, data.volume));
                }
                if (typeof data.brightness === 'number' && isFinite(data.brightness)) {
                  window.__wallpaperBrightness = Math.max(0, Math.min(1, data.brightness));
                }
                window.__wallpaperEnforce();
              });
              if (!window.__wallpaperPositionTimer) {
                window.__wallpaperPositionTimer = setInterval(function() {
                  var el = document.querySelector('video');
                  if (!el) return;
                  var msg = {event:'wallpaper-position', current: el.currentTime, duration: el.duration, ready: el.readyState, width: el.videoWidth};
                  try { window.parent.postMessage(msg, '{{origin}}'); } catch (e) {}
                }, 500);
              }
            }
            window.__wallpaperTimer = setInterval(window.__wallpaperEnforce, 2000);
          })();
          """;
    }

    /// <summary>
    /// One script carries both mute and pause so an older half cannot land after the newer half.
    /// </summary>
    /// <summary>
    /// Updates the sentence already loaded in the player shell. A missing sentence stays blank.
    /// </summary>
    internal static string BuildUnavailableMessageScript(string? message) =>
        "window.wallpaperSetUnavailable && window.wallpaperSetUnavailable("
        + System.Text.Json.JsonSerializer.Serialize(message ?? string.Empty)
        + ");";

    /// <summary>
    /// Updates the smaller line under the unavailable sentence. An empty string hides that line.
    /// </summary>
    internal static string BuildUnavailableDetailScript(string? detail) =>
        "window.wallpaperSetNoticeDetail && window.wallpaperSetNoticeDetail("
        + System.Text.Json.JsonSerializer.Serialize(detail ?? string.Empty)
        + ");";

    /// <summary>
    /// Updates the desktop loading sentence. A mismatched load id means this document is the previous page.
    /// </summary>
    internal static string BuildLoadingScript(string? message, int percent, int loadId)
    {
        var text = System.Text.Json.JsonSerializer.Serialize(message ?? string.Empty);
        var bounded = Math.Clamp(percent, 0, StreamLoadProgress.PictureCap);
        var id = loadId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var pct = bounded.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "(function(){var id=new URLSearchParams(location.search).get('loadid');"
            + "if(id!=='" + id + "')return 'pending';"
            + "if(window.__wallpaperPictureReady===true)return 'ready';"
            + "if(window.wallpaperSetLoading)window.wallpaperSetLoading(" + text + "," + pct + ");"
            + "return 'loading';})();";
    }

    internal static bool LoadingScriptReportsReady(string? result) =>
        result is not null && result.Contains("ready", StringComparison.Ordinal);

    internal static int ClampVolume(int volume) => Math.Clamp(volume, 0, 100);

    /// <summary>HTML media volume is 0 through 1. 100 becomes <c>1</c>, 40 becomes <c>0.4</c>.</summary>
    internal static string FormatGain(int volume) =>
        (ClampVolume(volume) / 100d).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    internal static int ClampBrightness(int brightness) => Math.Clamp(brightness, 0, 100);

    /// <summary>CSS brightness on the video element. 100 leaves the picture unchanged. This is not the volume.</summary>
    internal static string FormatBrightness(int brightness) =>
        (ClampBrightness(brightness) / 100d).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    internal static string BuildPlayerStateScript(bool muted, bool paused, int volume = 100, int brightness = 100)
    {
        var muteFunc = muted ? "mute" : "unMute";
        var pauseFunc = paused ? "pauseVideo" : "playVideo";
        var level = ClampVolume(volume);
        var gain = FormatGain(level);
        var bright = FormatBrightness(brightness);
        var videoMute = muted
            ? "el.muted = true; el.volume = 0;"
            : "el.muted = false; el.volume = " + gain + ";";
        var videoBright = "el.style.filter = 'brightness(" + bright + ")';";
        var videoTransport = paused
            ? "try { el.pause(); } catch (_) {}"
            : "try { var p = el.play(); if (p && p.catch) p.catch(function(){}); } catch (_) {}";
        return $$"""
          (function(){
            try {
              window.__wallpaperReady = true;
              window.__wallpaperMuted = {{(muted ? "true" : "false")}};
              window.__wallpaperPaused = {{(paused ? "true" : "false")}};
              window.__wallpaperVolume = {{gain}};
              window.__wallpaperBrightness = {{bright}};
              document.querySelectorAll('video').forEach(function(el) {
                {{videoMute}}
                {{videoBright}}
                {{videoTransport}}
              });
              var listen = JSON.stringify({event:'listening', id:'wallpaper', channel:'widget'});
              var muteMsg = JSON.stringify({event:'command', func:'{{muteFunc}}', args:[]});
              var volumeMsg = JSON.stringify({event:'command', func:'setVolume', args:[{{level.ToString(System.Globalization.CultureInfo.InvariantCulture)}}]});
              var pauseMsg = JSON.stringify({event:'command', func:'{{pauseFunc}}', args:[]});
              var state = {event:'wallpaper-state', muted: {{(muted ? "true" : "false")}}, paused: {{(paused ? "true" : "false")}}, volume: {{gain}}, brightness: {{bright}}};
              function send(win) {
                try { win.postMessage(listen, 'https://www.youtube.com'); } catch (_) {}
                try { win.postMessage(volumeMsg, 'https://www.youtube.com'); } catch (_) {}
                try { win.postMessage(muteMsg, 'https://www.youtube.com'); } catch (_) {}
                try { win.postMessage(pauseMsg, 'https://www.youtube.com'); } catch (_) {}
                try { win.postMessage(state, 'https://www.youtube.com'); } catch (_) {}
                try { win.postMessage(listen, '*'); } catch (_) {}
                try { win.postMessage(volumeMsg, '*'); } catch (_) {}
                try { win.postMessage(muteMsg, '*'); } catch (_) {}
                try { win.postMessage(pauseMsg, '*'); } catch (_) {}
                try { win.postMessage(state, '*'); } catch (_) {}
              }
              send(window);
              document.querySelectorAll('iframe').forEach(function(f) {
                if (f.contentWindow) send(f.contentWindow);
              });
              return '{{muteFunc}}+{{pauseFunc}}';
            } catch (e) { return 'error:' + e; }
          })();
          """;
    }

    /// <summary>
    /// The shell stores the latest time reported by the YouTube frame. Web messages stay off.
    /// </summary>
    internal const string PositionReadScript =
        "(function(){var p=window.__wallpaperPosition;if(!p)return null;return {current:p.current,duration:p.duration};})();";

    /// <summary>
    /// Moves a pre-recorded embed. A paused recording stays paused, because seekTo often starts playback.
    /// </summary>
    internal static string? BuildSeekScript(double seconds, bool remainPaused)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
        {
            return null;
        }

        var literal = seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var pauseCall = remainPaused
            ? "var pauseMsg = JSON.stringify({event:'command', func:'pauseVideo', args:[]});"
            : "var pauseMsg = null;";
        return $$"""
          (function(){
            var seconds = {{literal}};
            var prev = window.__wallpaperPosition || {};
            window.__wallpaperPosition = {current: seconds, duration: prev.duration || null};
            var seek = JSON.stringify({event:'command', func:'seekTo', args:[seconds, true]});
            var direct = {event:'wallpaper-seek', seconds: seconds};
            {{pauseCall}}
            function send(win) {
              try { win.postMessage(seek, 'https://www.youtube.com'); } catch (e) {}
              try { win.postMessage(seek, '*'); } catch (e) {}
              try { win.postMessage(direct, 'https://www.youtube.com'); } catch (e) {}
              try { win.postMessage(direct, '*'); } catch (e) {}
              if (pauseMsg) {
                try { win.postMessage(pauseMsg, 'https://www.youtube.com'); } catch (e) {}
                try { win.postMessage(pauseMsg, '*'); } catch (e) {}
              }
            }
            send(window);
            document.querySelectorAll('iframe').forEach(function(frame) {
              if (frame.contentWindow) send(frame.contentWindow);
            });
            return 'seek';
          })();
          """;
    }

    /// <summary>Mutes WebView audio output even when the YouTube player ignores script commands.</summary>
    private void ApplyOutputMute(bool muted)
    {
        try
        {
            if (_disposed || WebView.CoreWebView2 is null)
            {
                return;
            }

            WebView.CoreWebView2.IsMuted = muted;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            AppLog.Warn($"WebView IsMuted skipped: {ex.Message}");
        }
    }

    /// <summary>Stores the level used the next time player commands run. Safe before the WebView exists.</summary>
    public void RememberVolume(int volume)
    {
        lock (_gate)
        {
            _desiredVolume = ClampVolume(volume);
        }
    }

    /// <summary>
    /// Applies the newest level. Ticks that arrive while a script is running collapse into one
    /// follow-up, and they do not bump the player epoch, so a drag does not restart the script
    /// already in flight or trip the retry cap.
    /// </summary>
    public Task SetVolumeAsync(int volume)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        int generation;
        lock (_gate)
        {
            if (_disposed)
            {
                return Task.CompletedTask;
            }

            _desiredVolume = ClampVolume(volume);
            generation = ++_volumeGeneration;
        }

        if (!_volumeApply.TryBegin(generation))
        {
            return Task.CompletedTask;
        }

        return DrainVolumeAppliesAsync(allowRestart: true);
    }

    /// <summary>Stores the cap used the next time player commands run. Safe before the WebView exists.</summary>
    public void RememberBrightness(int brightness)
    {
        lock (_gate)
        {
            _desiredBrightness = ClampBrightness(brightness);
        }
    }

    /// <summary>
    /// Applies the newest brightness cap through the same coalesced player script as volume.
    /// A drag does not restart the script already in flight. The level does not change audio volume.
    /// </summary>
    public Task SetBrightnessAsync(int brightness)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        int generation;
        lock (_gate)
        {
            if (_disposed)
            {
                return Task.CompletedTask;
            }

            _desiredBrightness = ClampBrightness(brightness);
            generation = ++_volumeGeneration;
        }

        if (!_volumeApply.TryBegin(generation))
        {
            return Task.CompletedTask;
        }

        return DrainVolumeAppliesAsync(allowRestart: true);
    }

    private async Task DrainVolumeAppliesAsync(bool allowRestart)
    {
        var stoppedCleanly = false;
        try
        {
            while (!_disposed)
            {
                int generation;
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    generation = _volumeGeneration;
                }

                await ApplyPlayerCommandsAsync();
                if (_disposed)
                {
                    return;
                }

                if (!_volumeApply.ContinueAfter(generation))
                {
                    stoppedCleanly = true;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Volume apply stopped: {ex.Message}");
        }
        finally
        {
            if (!stoppedCleanly)
            {
                if (_disposed || !allowRestart)
                {
                    _volumeApply.ForceIdle();
                }
                else if (_volumeApply.AbandonAndRestartIfPending())
                {
                    _ = DrainVolumeAppliesAsync(allowRestart: false);
                }
            }
        }
    }

    public async Task SetMutedAsync(bool muted)
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _desiredMuted = muted;
            _playerEpoch++;
        }

        await ApplyPlayerCommandsAsync();
    }

    public async Task SetPausedAsync(bool paused)
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _desiredPaused = paused;
            _playerEpoch++;
        }

        await ApplyPlayerCommandsAsync();
    }

    /// <summary>
    /// Keep a still preview of the current picture over the player while the next stream loads.
    /// The preview stays in memory. It is not written to disk and it is not a saved video.
    /// </summary>
    internal async Task HoldLastPictureAsync()
    {
        _heldForThisNavigation = false;
        if (_disposed || _holdingPicture || _webviewSuspended || WebView.CoreWebView2 is null || !IsVisible)
        {
            return;
        }

        try
        {
            using var stream = new System.IO.MemoryStream();
            await WebView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            if (!HeldPicture.CanHold(stream.Length))
            {
                return;
            }

            stream.Position = 0;
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            if (Content is not System.Windows.Controls.Grid grid)
            {
                return;
            }

            _heldPicture ??= new System.Windows.Controls.Image
            {
                Stretch = System.Windows.Media.Stretch.Fill,
                IsHitTestVisible = false
            };
            _heldPicture.Source = image;
            if (!grid.Children.Contains(_heldPicture))
            {
                grid.Children.Add(_heldPicture);
            }

            _holdingPicture = true;
            _heldForThisNavigation = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Last picture could not be held: " + ex.Message);
        }
    }

    internal void ReleaseHeldPicture()
    {
        _heldForThisNavigation = false;
        if (_heldPicture is not null)
        {
            _heldPicture.Source = null;
            if (Content is System.Windows.Controls.Grid grid)
            {
                grid.Children.Remove(_heldPicture);
            }
        }

        _holdingPicture = false;
    }

    /// <summary>True when the picture is up and the loading message should come down.</summary>
    public async Task<bool> UpdateLoadingAsync(string message, int percent)
    {
        if (_disposed)
        {
            return true;
        }

        bool active;
        int loadId;
        lock (_gate)
        {
            if (_disposed)
            {
                return true;
            }

            active = _loadingOverlayActive;
            loadId = _loadingId;
        }

        if (!active)
        {
            // The next document may still be navigating. Keep the estimate running.
            return false;
        }

        if (!await _playerApply.WaitAsync(0))
        {
            return false;
        }

        try
        {
            if (_disposed || _webviewSuspended || WebView.CoreWebView2 is null)
            {
                return false;
            }

            var result = await WebView.CoreWebView2.ExecuteScriptAsync(BuildLoadingScript(message, percent, loadId));
            var ready = LoadingScriptReportsReady(result);
            if (ready)
            {
                lock (_gate)
                {
                    _loadingOverlayActive = false;
                }
            }

            return ready;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            AppLog.Warn($"Loading message skipped: {ex.Message}");
            return false;
        }
        finally
        {
            _playerApply.Release();
        }
    }

    /// <summary>
    /// Null means a command was already using the player, so the caller keeps the time it already has.
    /// </summary>
    public async Task<RecordingTransport.PlaybackSample?> TryReadPositionAsync()
    {
        if (_disposed || !await _playerApply.WaitAsync(0))
        {
            return null;
        }

        try
        {
            if (_disposed || _webviewSuspended || WebView.CoreWebView2 is null
                || !YouTubeUrlHelper.ShouldUsePlayerShell(_lastNavigatedUrl))
            {
                return RecordingTransport.PlaybackSample.Missing;
            }

            var json = await WebView.CoreWebView2.ExecuteScriptAsync(PositionReadScript);
            return RecordingTransport.ParseSample(json);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            AppLog.Warn($"Playback position read skipped: {ex.Message}");
            return null;
        }
        finally
        {
            _playerApply.Release();
        }
    }

    public async Task SeekAsync(double seconds, bool remainPaused)
    {
        var script = BuildSeekScript(seconds, remainPaused);
        if (_disposed || script is null)
        {
            return;
        }

        await _playerApply.WaitAsync();
        try
        {
            if (_disposed || _webviewSuspended || WebView.CoreWebView2 is null
                || !YouTubeUrlHelper.ShouldUsePlayerShell(_lastNavigatedUrl))
            {
                return;
            }

            await WebView.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            AppLog.Warn($"Seek skipped: {ex.Message}");
        }
        finally
        {
            _playerApply.Release();
        }
    }

    /// <summary>
    /// The playing page already has its error sentence. Change that sentence without reloading the video.
    /// A suspended embed remembers it until resume. A deferred navigation keeps the sentence on that navigation.
    /// </summary>
    public async Task SetEmbedUnavailableMessageAsync(string? message)
    {
        if (_disposed)
        {
            return;
        }

        var applyNow = false;
        lock (_gate)
        {
            _embedUnavailableMessage = message;
            _embedUnavailableOverride = true;
            if (_deferredUrl is not null && YouTubeUrlHelper.ShouldUsePlayerShell(_deferredUrl))
            {
                _deferredUnavailableMessage = message;
            }

            applyNow = !_webviewSuspended && YouTubeUrlHelper.ShouldUsePlayerShell(_lastNavigatedUrl);
        }

        if (applyNow)
        {
            await ApplyEmbedUnavailableOverrideAsync();
        }
    }

    private async Task ApplyEmbedUnavailableOverrideAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await EnsureWebViewAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        await _playerApply.WaitAsync();
        try
        {
            string? script;
            lock (_gate)
            {
                if (_disposed
                    || _webviewSuspended
                    || WebView.CoreWebView2 is null
                    || !_embedUnavailableOverride
                    || !YouTubeUrlHelper.ShouldUsePlayerShell(_lastNavigatedUrl))
                {
                    return;
                }

                script = BuildUnavailableMessageScript(_embedUnavailableMessage);
            }

            try
            {
                await WebView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
            {
                AppLog.Warn($"Could not update the unavailable message: {ex.Message}");
            }
        }
        finally
        {
            _playerApply.Release();
        }
    }

    /// <summary>
    /// Pushes the smaller unavailable line into the player page already on screen.
    /// The callback runs after this waits its turn, so a newer check or toggle wins.
    /// </summary>
    public async Task SetUnavailableFollowUpAsync(Func<string?> latestDetail)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await EnsureWebViewAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        await _playerApply.WaitAsync();
        try
        {
            string? script = null;
            lock (_gate)
            {
                var detail = latestDetail();
                if (_webviewSuspended)
                {
                    _deferredUnavailableDetail = detail;
                }

                if (_disposed
                    || _webviewSuspended
                    || WebView.CoreWebView2 is null
                    || (!YouTubeUrlHelper.ShouldUsePlayerShell(_lastNavigatedUrl)
                        && !YouTubeUrlHelper.ShellIsNotice(_lastNavigatedUrl)))
                {
                    return;
                }

                script = BuildUnavailableDetailScript(detail);
            }

            if (script is null)
            {
                return;
            }

            try
            {
                await WebView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
            {
                AppLog.Warn($"Could not update the unavailable detail: {ex.Message}");
            }
        }
        finally
        {
            _playerApply.Release();
        }
    }

    /// <summary>
    /// Apply the newest mute and pause together. Overlapping calls share one queue and drop a sample
    /// that a newer toggle replaced while a script was awaiting.
    /// </summary>
    private async Task ApplyPlayerCommandsAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await EnsureWebViewAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        await _playerApply.WaitAsync();
        try
        {
            lock (_gate)
            {
                if (_disposed || _webviewSuspended)
                {
                    return;
                }
            }

            for (var attempt = 0; attempt < 8 && !_disposed; attempt++)
            {
                if (WebView.CoreWebView2 is null)
                {
                    return;
                }

                int epoch;
                bool muted;
                bool paused;
                int volume;
                int brightness;
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    epoch = _playerEpoch;
                    muted = _desiredMuted;
                    paused = _desiredPaused;
                    volume = _desiredVolume;
                    brightness = _desiredBrightness;
                }

                ApplyOutputMute(muted);
                try
                {
                    var result = await WebView.CoreWebView2.ExecuteScriptAsync(
                        BuildPlayerStateScript(muted, paused, volume, brightness));
                    Debug.WriteLine($"Player command result: {result}");
                }
                catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
                {
                    AppLog.Warn($"Player command skipped: {ex.Message}");
                    return;
                }

                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    if (!PlayerCommandIsCurrent(epoch, _playerEpoch))
                    {
                        continue;
                    }

                    muted = _desiredMuted;
                }

                ApplyOutputMute(muted);
                return;
            }

            if (!_disposed)
            {
                AppLog.Warn("Player mute/pause kept changing; stopped after 8 attempts.");
            }
        }
        finally
        {
            _playerApply.Release();
        }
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

            // TrySuspendAsync throws while the controller is visible, so a lock used to leave the livestream decoding.
            await _playerApply.WaitAsync();
            try
            {
                if (_disposed || WebView.CoreWebView2 is null)
                {
                    return;
                }

                lock (_gate)
                {
                    _webviewSuspended = true;
                }

                WebView.Visibility = Visibility.Collapsed;
                if (WebView.CoreWebView2.IsSuspended)
                {
                    AppLog.Info("WebView2 already suspended.");
                    return;
                }

                var ok = await WebView.CoreWebView2.TrySuspendAsync();
                AppLog.Info($"WebView2 TrySuspendAsync => {ok}");
            }
            finally
            {
                _playerApply.Release();
            }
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

            await _playerApply.WaitAsync();
            try
            {
                if (_disposed || WebView.CoreWebView2 is null)
                {
                    return;
                }

                lock (_gate)
                {
                    _webviewSuspended = false;
                }

                WebView.Visibility = Visibility.Visible;
                WebView.CoreWebView2.Resume();
                AppLog.Info("WebView2 resumed.");
            }
            finally
            {
                _playerApply.Release();
            }

            string? deferredUrl;
            string? deferredUnavailable;
            string? deferredDetail;
            string? deferredLoading;
            int? deferredLoadingPercent;
            bool deferredForce;
            bool deferredReset;
            bool muted;
            bool paused;
            lock (_gate)
            {
                deferredUrl = _deferredUrl;
                deferredUnavailable = _deferredUnavailableMessage;
                deferredDetail = _deferredUnavailableDetail;
                deferredLoading = _deferredLoadingMessage;
                deferredLoadingPercent = _deferredLoadingPercent;
                deferredForce = _deferredForce;
                deferredReset = _deferredResetBudget;
                _deferredUrl = null;
                _deferredUnavailableMessage = null;
                _deferredUnavailableDetail = null;
                _deferredLoadingMessage = null;
                _deferredLoadingPercent = null;
                muted = _desiredMuted;
                paused = _desiredPaused;
            }

            if (deferredUrl is not null)
            {
                await NavigateAsync(
                    deferredUrl,
                    muted,
                    paused,
                    deferredForce,
                    deferredReset,
                    deferredUnavailable,
                    deferredLoading,
                    deferredLoadingPercent,
                    deferredDetail);
            }
            else
            {
                await ApplyPlayerCommandsAsync();
                await ApplyEmbedUnavailableOverrideAsync();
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

    /// <summary>
    /// Wait until mute, suspend, or another player command releases its turn.
    /// Quit calls this before disposing the WebView so teardown does not overlap that work.
    /// </summary>
    public async Task DrainPlayerWorkAsync(TimeSpan timeout)
    {
        if (_disposed || timeout <= TimeSpan.Zero)
        {
            return;
        }

        if (!await _playerApply.WaitAsync(timeout))
        {
            AppLog.Warn("Player work was still running when quit continued.");
            return;
        }

        _playerApply.Release();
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
            WebViewNeedsReload = null;
            NavigationFailedNeedsRetry = null;
        }

        CancelProcessFailureReset();

        try
        {
            if (_webViewReady && WebView.CoreWebView2 is not null)
            {
                var core = WebView.CoreWebView2;
                DetachCoreGuards(core);
                _processFailedHandler = null;

                try
                {
                    core.Navigate("about:blank");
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
