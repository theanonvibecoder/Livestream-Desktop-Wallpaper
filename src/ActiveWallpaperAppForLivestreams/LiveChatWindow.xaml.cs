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
    private bool _guardsAttached;
    private bool _held;
    private string? _shownUrl;
    private string? _pendingUrl;
    private int _chatRequest;
    private int _pendingRequest;
    private ulong? _pendingNavigationId;
    private ulong? _firstNavigationId;
    private readonly HashSet<ulong> _pendingNavigationIds = [];
    private Task? _initTask;
    private bool _reloadChatAfterSignIn;
    private int _signInReloadGeneration;
    private string? _youtubeSignInContinue;
    private int _youtubeSignInHandoffStep;

    internal System.Drawing.Color ChatViewBackground => ChatView.DefaultBackgroundColor;

    internal event EventHandler? ClosedByUser;
    internal event EventHandler? PlacementChanged;

    private bool _focusWhenShown;

    internal LiveChatWindow()
    {
        ShowActivated = false;
        InitializeComponent();
        System.Windows.Automation.AutomationProperties.SetLiveSetting(
            StatusText,
            System.Windows.Automation.AutomationLiveSetting.Polite);
        ApplyChatDarkMode();
        HighContrastWindow.Apply(this);
        HighContrastWindow.Watch(this);
        ChatView.CreationProperties = LiveChatPolicy.CreateChatCreationProperties();
        PlaceNearTray();
        Closed += OnClosed;
        LocationChanged += (_, _) => PlacementChanged?.Invoke(this, EventArgs.Empty);
        SizeChanged += (_, _) => PlacementChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void RestorePlacement(double? left, double? top, double? width, double? height)
    {
        if (!LiveChatPlacement.TryRestore(
                left,
                top,
                width,
                height,
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight,
                out var restoredLeft,
                out var restoredTop,
                out var restoredWidth,
                out var restoredHeight))
        {
            PlaceNearTray();
            return;
        }

        Left = restoredLeft;
        Top = restoredTop;
        Width = restoredWidth;
        Height = restoredHeight;
    }

    internal bool TryReadPlacement(out double left, out double top, out double width, out double height)
    {
        left = Left;
        top = Top;
        width = ActualWidth > 0 ? ActualWidth : Width;
        height = ActualHeight > 0 ? ActualHeight : Height;
        return LiveChatPlacement.IsUsable(left, top, width, height);
    }

    /// <summary>
    /// Moves focus into the chat window after the leaf menu opens it.
    /// Showing the window still does not activate it by itself.
    /// </summary>
    internal void FocusFromLeafMenu()
    {
        if (_closed)
        {
            return;
        }

        if (!IsVisible)
        {
            _focusWhenShown = true;
            return;
        }

        _focusWhenShown = false;
        Activate();
        Focus();
        ChatView.Focus();
    }

    internal async Task ShowChatAsync(string? videoId, bool replay)
    {
        if (_closed)
        {
            return;
        }

        var request = ++_chatRequest;
        var url = LiveChatPolicy.BuildChatUrl(videoId, replay);
        if (url is null || !LiveChatPolicy.IsAllowedNavigation(url))
        {
            if (!LiveChatPolicy.IsCurrentChatRequest(request, _chatRequest))
            {
                return;
            }

            _shownUrl = null;
            _pendingUrl = null;
            _pendingNavigationId = null;
            _firstNavigationId = null;
            _pendingNavigationIds.Clear();
            SetChatStatus("Live chat needs the current stream's video. It opens here when that video is known.");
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
            if (LiveChatPolicy.IsCurrentChatRequest(request, _chatRequest))
            {
                SetChatStatus("Live chat could not start. The WebView2 Runtime may be missing.");
            }

            return;
        }

        if (_closed
            || ChatView.CoreWebView2 is null
            || !LiveChatPolicy.IsCurrentChatRequest(request, _chatRequest))
        {
            return;
        }

        if (LiveChatPolicy.ShouldSkipChatNavigation(_shownUrl, url))
        {
            return;
        }

        // The same video is already loading. Keep that document and accept its completion for this request.
        if (LiveChatPolicy.ShouldSkipChatNavigation(_pendingUrl, url))
        {
            _pendingRequest = request;
            return;
        }

        // A different video loads its own chat document. Showing that chat without script access needs this navigation.
        _pendingUrl = url;
        _pendingRequest = request;
        _pendingNavigationId = null;
        _firstNavigationId = null;
        _pendingNavigationIds.Clear();
        SetChatStatus(replay
            ? "YouTube chat replay for the current video. Links and new windows stay closed."
            : "YouTube live chat for the current stream. Links and new windows stay closed.");
        ChatView.CoreWebView2.Navigate(url);
    }

    internal async Task SetPlaybackHeldAsync(bool held)
    {
        if (_closed)
        {
            return;
        }

        _held = held;
        if (held)
        {
            if (IsVisible)
            {
                Hide();
            }

            try
            {
                if (_ready && ChatView.CoreWebView2 is not null)
                {
                    ChatView.Visibility = Visibility.Collapsed;
                    if (!ChatView.CoreWebView2.IsSuspended)
                    {
                        await ChatView.CoreWebView2.TrySuspendAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Live chat suspend failed: " + ex.Message);
            }

            return;
        }

        try
        {
            ChatView.Visibility = Visibility.Visible;
            ChatView.CoreWebView2?.Resume();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Live chat resume failed: " + ex.Message);
        }

        if (!_closed && !_held && !IsVisible)
        {
            Show();
            if (_focusWhenShown)
            {
                FocusFromLeafMenu();
            }
        }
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

    /// <summary>Keeps the visible status wording and names that status for a screen reader.</summary>
    private void SetChatStatus(string text)
    {
        StatusText.Text = text;
        System.Windows.Automation.AutomationProperties.SetName(StatusText, text);
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(StatusText)
            ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(StatusText);
        peer?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private async Task EnsureChatAsync()
    {
        if (_ready)
        {
            return;
        }

        _initTask ??= InitializeAsync();
        try
        {
            await _initTask;
        }
        catch
        {
            _initTask = null;
            _ready = false;
            throw;
        }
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
        if (!_guardsAttached)
        {
            AttachGuards(core);
            _guardsAttached = true;
        }

        ApplyChatDarkMode();
        HighContrastWindow.Apply(this);
        _ready = true;
        if (_held)
        {
            await SetPlaybackHeldAsync(true);
        }
        AppLog.Info(
            "Live chat WebView2 initialized in "
            + LiveChatPolicy.UserDataFolderName
            + " profile "
            + (core.Profile?.ProfileName ?? "(default)")
            + ".");
    }

    /// <summary>
    /// Dark window and page background so YouTube chat's light text is readable.
    /// High Contrast applies system colors after this, when that setting is on.
    /// </summary>
    internal void ApplyChatDarkMode()
    {
        var window = System.Windows.Media.Color.FromRgb(15, 15, 15);
        var text = System.Windows.Media.Color.FromRgb(241, 241, 241);
        Background = new System.Windows.Media.SolidColorBrush(window);
        Foreground = new System.Windows.Media.SolidColorBrush(text);
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(text);
        ChatView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 15, 15, 15);
        try
        {
            if (ChatView.CoreWebView2?.Profile is { } profile)
            {
                profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Live chat could not request the dark color scheme: " + ex.Message);
        }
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
        core.NavigationStarting += OnChatNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WindowCloseRequested += OnWindowCloseRequested;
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

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var current = ChatView.CoreWebView2?.Source;
        var chatUrl = LiveChatPolicy.ChatUrlAfterSignInClose(_shownUrl, _pendingUrl);
        RememberYouTubeSignInContinue(current);
        RememberYouTubeSignInContinue(e.Uri);
        if (LiveChatPolicy.IsAllowedNavigation(current) && LiveChatPolicy.IsAllowedSignInNavigation(e.Uri))
        {
            _youtubeSignInHandoffStep = 0;
        }

        if (LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(current, e.Uri, chatUrl))
        {
            e.Cancel = true;
            if (TryContinueYouTubeSignIn(chatUrl))
            {
                return;
            }

            AppLog.Info("Live chat sign-in finished; returning to the chat page.");
            ReturnToChatAfterSignIn(chatUrl);
            return;
        }

        if (LiveChatPolicy.SignInIsReturningToChat(current, e.Uri))
        {
            _reloadChatAfterSignIn = true;
        }

        if (!LiveChatPolicy.IsAllowedChatDocumentNavigation(e.Uri))
        {
            e.Cancel = true;
            AppLog.Warn("Blocked live chat navigation to " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
        }
    }

    private void OnChatNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (_pendingUrl is not null
            && LiveChatPolicy.IsCurrentChatRequest(_pendingRequest, _chatRequest)
            && LiveChatPolicy.BelongsToPendingChatLoad(_pendingUrl, e.Uri))
        {
            _pendingNavigationId = e.NavigationId;
            _firstNavigationId ??= e.NavigationId;
            _pendingNavigationIds.Add(e.NavigationId);
        }
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (LiveChatPolicy.IsAllowedFrameNavigation(e.Uri))
        {
            return;
        }

        var top = ChatView.CoreWebView2?.Source;
        if (LiveChatPolicy.IsAllowedSignInNavigation(top) && LiveChatPolicy.IsAllowedSignInFrame(e.Uri))
        {
            return;
        }

        e.Cancel = true;
        AppLog.Warn("Blocked live chat frame navigation to " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        var chatUrl = LiveChatPolicy.ChatUrlAfterSignInClose(_shownUrl, _pendingUrl);
        if (ChatView.CoreWebView2 is not null
            && LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(ChatView.CoreWebView2.Source, e.Uri, chatUrl))
        {
            RememberYouTubeSignInContinue(ChatView.CoreWebView2.Source);
            if (TryContinueYouTubeSignIn(chatUrl))
            {
                return;
            }

            AppLog.Info("Live chat sign-in finished; returning to the chat page.");
            ReturnToChatAfterSignIn(chatUrl);
            return;
        }

        if (ChatView.CoreWebView2 is not null
            && (LiveChatPolicy.IsAllowedSignInNavigation(e.Uri) || LiveChatPolicy.IsAllowedNavigation(e.Uri)))
        {
            ChatView.CoreWebView2.Navigate(e.Uri);
            return;
        }

        AppLog.Warn("Blocked a live chat new window on " + YouTubeUrlHelper.HostForLog(e.Uri) + ".");
    }

    /// <summary>
    /// Sign-in can finish by asking to close the window that created the passkey.
    /// Return to the chat page and leave the chat window open.
    /// </summary>
    private void OnWindowCloseRequested(object? sender, object e)
    {
        var chatUrl = LiveChatPolicy.ChatUrlAfterSignInClose(_shownUrl, _pendingUrl);
        var current = ChatView.CoreWebView2?.Source;
        if (!LiveChatPolicy.ShouldReturnToChatAfterWindowClose(current, chatUrl) || ChatView.CoreWebView2 is null)
        {
            return;
        }

        ReturnToChatAfterSignIn(chatUrl);
    }

    private void RememberYouTubeSignInContinue(string? uri)
    {
        var continued = LiveChatPolicy.YouTubeSignInContinueUrl(uri);
        if (continued is not null)
        {
            _youtubeSignInContinue = continued;
        }
    }

    /// <summary>
    /// Google sign-in can finish before YouTube has set its own session.
    /// Start that YouTube handoff once. If it continues to the account page,
    /// open the YouTube sign-in return once, then return to chat.
    /// </summary>
    private bool TryContinueYouTubeSignIn(string? chatUrl)
    {
        if (ChatView.CoreWebView2 is null)
        {
            return false;
        }

        var current = ChatView.CoreWebView2.Source;
        if (LiveChatPolicy.ShouldFinishYouTubeSignIn(
                current,
                "https://myaccount.google.com/",
                chatUrl,
                _youtubeSignInHandoffStep != 0))
        {
            var handoff = LiveChatPolicy.YouTubeSignInHandoffUrl(_youtubeSignInContinue, chatUrl);
            if (handoff is null)
            {
                return false;
            }

            _youtubeSignInHandoffStep = 1;
            AppLog.Info("Live chat sign-in finished; completing the YouTube sign-in.");
            ChatView.CoreWebView2.Navigate(handoff);
            return true;
        }

        if (!LiveChatPolicy.ShouldOpenYouTubeSignInReturn(
                current,
                "https://myaccount.google.com/",
                chatUrl,
                _youtubeSignInHandoffStep))
        {
            return false;
        }

        var signInReturn = LiveChatPolicy.YouTubeSignInReturnUrl(_youtubeSignInContinue, chatUrl);
        if (signInReturn is null || !LiveChatPolicy.IsAllowedSignInNavigation(signInReturn))
        {
            return false;
        }

        _youtubeSignInHandoffStep = 2;
        AppLog.Info("Live chat sign-in finished; opening the YouTube sign-in return.");
        ChatView.CoreWebView2.Navigate(signInReturn);
        return true;
    }

    /// <summary>
    /// Show the chat page again after sign-in. The first load can still ask to log in,
    /// so that page is loaded once more after it arrives.
    /// </summary>
    private void ReturnToChatAfterSignIn(string? chatUrl)
    {
        if (string.IsNullOrWhiteSpace(chatUrl) || ChatView.CoreWebView2 is null)
        {
            return;
        }

        _reloadChatAfterSignIn = true;
        ChatView.CoreWebView2.Navigate(chatUrl);
    }

    private async void ReloadChatAfterSignInAsync()
    {
        var generation = ++_signInReloadGeneration;
        await Task.Delay(800);
        if (_closed || generation != _signInReloadGeneration || ChatView.CoreWebView2 is null)
        {
            return;
        }

        var chatUrl = LiveChatPolicy.ChatUrlAfterSignInClose(_shownUrl, _pendingUrl);
        if (chatUrl is null)
        {
            return;
        }

        AppLog.Info("Live chat reloaded after sign-in so the finished login is shown.");
        ChatView.CoreWebView2.Navigate(chatUrl);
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

        if (e.IsSuccess && LiveChatPolicy.ShouldReloadChatAfterSignInReturn(_reloadChatAfterSignIn, core.Source))
        {
            _reloadChatAfterSignIn = false;
            ReloadChatAfterSignInAsync();
        }

        if (!LiveChatPolicy.AcceptsCurrentChatCompletion(
                _pendingRequest,
                _chatRequest,
                e.NavigationId,
                _pendingNavigationIds,
                _firstNavigationId,
                _pendingUrl,
                (sender as CoreWebView2)?.Source))
        {
            return;
        }

        if (!e.IsSuccess)
        {
            SetChatStatus(LiveChatPolicy.ChatLoadFailedStatus);
            LiveChatPolicy.DropCompletedNavigationIds(_pendingNavigationIds, e.NavigationId);
            return;
        }

        var current = core.Source;
        if (LiveChatPolicy.ShouldRememberShownUrl(e.IsSuccess, current))
        {
            _shownUrl = _pendingUrl;
            LiveChatPolicy.DropCompletedNavigationIds(_pendingNavigationIds, e.NavigationId);
            return;
        }

        if (LiveChatPolicy.ShouldBlankAfterNavigation(e.IsSuccess, current))
        {
            AppLog.Warn("Live chat left the allow-list; returning to a blank page.");
            _shownUrl = null;
            LiveChatPolicy.DropCompletedNavigationIds(_pendingNavigationIds, e.NavigationId);
            core.Navigate("about:blank");
            return;
        }

        LiveChatPolicy.DropCompletedNavigationIds(_pendingNavigationIds, e.NavigationId);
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
