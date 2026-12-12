using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>
/// Dedicated window that displays YouTube's own live chat page.
/// The app does not read, rewrite, or script the chat document.
/// </summary>
public partial class LiveChatWindow : Window
{
    private bool _ready;
    private bool _closed;
    private string? _shownUrl;
    private Task? _initTask;

    internal event EventHandler? ClosedByUser;

    internal LiveChatWindow()
    {
        ShowActivated = false;
        InitializeComponent();
        PlaceNearTray();
        Closed += OnClosed;
    }

    internal async Task ShowChatAsync(string? videoId, bool replay)
    {
        if (_closed)
        {
            return;
        }

        var url = LiveChatPolicy.BuildChatUrl(videoId, replay);
        if (url is null || !LiveChatPolicy.IsAllowedNavigation(url))
        {
            _shownUrl = null;
            StatusText.Text = "Live chat needs the current stream's video. It opens here when that video is known.";
            if (_ready && ChatView.CoreWebView2 is not null)
            {
                ChatView.CoreWebView2.Navigate("about:blank");
            }

            return;
        }

        try
        {
            await EnsureChatAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("Live chat WebView2 failed to initialize.", ex);
            StatusText.Text = "Live chat could not start. The WebView2 Runtime may be missing.";
            return;
        }

        if (_closed || ChatView.CoreWebView2 is null)
        {
            return;
        }

        if (string.Equals(_shownUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        _shownUrl = url;
        StatusText.Text = replay
            ? "YouTube chat replay for the current video. Links and new windows stay closed."
            : "YouTube live chat for the current stream. Links and new windows stay closed.";
        ChatView.CoreWebView2.Navigate(url);
    }

    internal void CloseFromApp()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        Close();
    }

    private async Task EnsureChatAsync()
    {
        if (_ready)
        {
            return;
        }

        _initTask ??= InitializeAsync();
        await _initTask;
    }

    private async Task InitializeAsync()
    {
        var folder = LiveChatPolicy.UserDataFolder();
        System.IO.Directory.CreateDirectory(folder);

        var environment = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: folder,
            options: new CoreWebView2EnvironmentOptions
            {
                AreBrowserExtensionsEnabled = false,
                ExclusiveUserDataFolderAccess = true
            });

        try
        {
            var controller = environment.CreateCoreWebView2ControllerOptions();
            controller.ProfileName = LiveChatPolicy.ProfileName;
            controller.IsInPrivateModeEnabled = false;
            await ChatView.EnsureCoreWebView2Async(environment, controller);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Live chat profile isolation fell back to the separate user-data folder: " + ex.Message);
            if (ChatView.CoreWebView2 is null)
            {
                await ChatView.EnsureCoreWebView2Async(environment);
            }
        }

        if (_closed)
        {
            return;
        }

        var core = ChatView.CoreWebView2
                   ?? throw new InvalidOperationException("Live chat WebView2 core missing after init.");

        ApplyLockedSettings(core);
        AttachGuards(core);
        _ready = true;
        AppLog.Info(
            "Live chat WebView2 initialized in "
            + LiveChatPolicy.UserDataFolderName
            + " profile "
            + (core.Profile?.ProfileName ?? "(default)")
            + ".");
    }

    private static void ApplyLockedSettings(CoreWebView2 core)
    {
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
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsReputationCheckingRequired = true;
        settings.IsBuiltInErrorPageEnabled = true;

        try
        {
            core.Profile.IsGeneralAutofillEnabled = false;
            core.Profile.IsPasswordAutosaveEnabled = false;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Live chat could not set profile autofill flags: " + ex.Message);
        }
    }

    private void AttachGuards(CoreWebView2 core)
    {
        core.NavigationStarting += OnNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.PermissionRequested += OnPermissionRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.ContextMenuRequested += OnContextMenuRequested;
        core.ScriptDialogOpening += OnScriptDialogOpening;
        core.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
        core.ClientCertificateRequested += OnClientCertificateRequested;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        core.SaveAsUIShowing += OnSaveAsUIShowing;
        core.ServerCertificateErrorDetected += OnServerCertificateErrorDetected;
        core.NavigationCompleted += OnNavigationCompleted;
    }

    private static void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!LiveChatPolicy.IsAllowedNavigation(e.Uri))
        {
            e.Cancel = true;
            AppLog.Warn("Blocked live chat navigation to " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
        }
    }

    private static void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!LiveChatPolicy.IsAllowedNavigation(e.Uri))
        {
            e.Cancel = true;
            AppLog.Warn("Blocked live chat frame navigation to " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        AppLog.Warn("Blocked a live chat new window on " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
    }

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
        AppLog.Info("Denied live chat permission " + e.PermissionKind + ".");
    }

    private static void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        AppLog.Warn("Cancelled a live chat download.");
    }

    private static void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        e.Handled = true;
    }

    /// <summary>
    /// Default dialogs are off. Accept alert and beforeunload so the page is not left waiting.
    /// Confirm and prompt stay unanswered.
    /// </summary>
    private static void OnScriptDialogOpening(object? sender, CoreWebView2ScriptDialogOpeningEventArgs e)
    {
        AppLog.Info("Suppressed a live chat script dialog " + e.Kind + ".");
        if (e.Kind is CoreWebView2ScriptDialogKind.Alert or CoreWebView2ScriptDialogKind.Beforeunload)
        {
            e.Accept();
        }
    }

    private static void OnBasicAuthenticationRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        e.Cancel = true;
    }

    private static void OnClientCertificateRequested(object? sender, CoreWebView2ClientCertificateRequestedEventArgs e)
    {
        e.Cancel = true;
    }

    private static void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        e.Cancel = true;
    }

    private static void OnSaveAsUIShowing(object? sender, CoreWebView2SaveAsUIShowingEventArgs e)
    {
        e.Cancel = true;
        e.SuppressDefaultDialog = true;
    }

    private static void OnServerCertificateErrorDetected(object? sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
    {
        e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (sender is not CoreWebView2 core)
        {
            return;
        }

        var current = core.Source;
        if (!LiveChatPolicy.IsAllowedNavigation(current)
            && !string.Equals(current, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            AppLog.Warn("Live chat left the allow-list; returning to a blank page.");
            core.Navigate("about:blank");
        }
    }

    private void PlaceNearTray()
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 16);
        Top = Math.Max(area.Top, area.Bottom - Height - 16);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        var notify = !_closed;
        _closed = true;
        try
        {
            ChatView.Dispose();
        }
        catch
        {
            // The control may already be gone.
        }

        if (notify)
        {
            ClosedByUser?.Invoke(this, EventArgs.Empty);
        }
    }
}
