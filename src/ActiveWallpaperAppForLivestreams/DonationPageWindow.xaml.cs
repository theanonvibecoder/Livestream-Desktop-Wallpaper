using System.Net;
using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>
/// Locked-down window for a donation or About page.
/// Redirects are checked before they load. The browser reaches the checked public address
/// through a loopback proxy, and TLS still validates the original host name.
/// </summary>
public partial class DonationPageWindow : Window
{
    private readonly DonationPageProxy _proxy = new();
    private readonly object _gate = new();
    private Func<string, bool> _hostMayOpen = _ => false;
    private Action<string, DonationLinks.PublicAddressCheck, bool>? _onBlocked;
    private Action<string, bool>? _onUnexpectedHost;
    private bool _aboutPage;
    private bool _ready;
    private bool _closed;
    private bool _guardsAttached;
    private string? _allowedUrl;
    private int _checkGeneration;
    private Task? _initTask;

    internal DonationPageWindow()
    {
        InitializeComponent();
        PageView.CreationProperties = new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
        {
            UserDataFolder = DonationPagePolicy.UserDataFolder(),
            AdditionalBrowserArguments = DonationPagePolicy.BrowserArguments(_proxy.Port)
        };
        Closed += OnClosed;
    }

    internal void ShowChecking(bool aboutPage)
    {
        if (_closed)
        {
            return;
        }

        _aboutPage = aboutPage;
        Title = aboutPage ? "About page" : "Donation page";
        StatusText.Text = aboutPage
            ? "Checking the About address before this page opens."
            : "Checking the donation address before this page opens.";
        if (!IsVisible)
        {
            Show();
        }
    }

    internal async Task<bool> ShowPageAsync(
        string url,
        IPAddress address,
        Func<string, bool> hostMayOpen,
        bool aboutPage,
        Action<string, DonationLinks.PublicAddressCheck, bool> onBlocked,
        Action<string, bool> onUnexpectedHost)
    {
        if (_closed || DonationLinks.IsNonPublicAddress(address) || !DonationLinks.TryNormalize(url, out var safe))
        {
            return false;
        }

        _hostMayOpen = hostMayOpen;
        _onBlocked = onBlocked;
        _onUnexpectedHost = onUnexpectedHost;
        _aboutPage = aboutPage;
        Title = aboutPage ? "About page" : "Donation page";

        if (!Uri.TryCreate(safe, UriKind.Absolute, out var uri))
        {
            return false;
        }

        PinHost(uri, address);
        _ = _proxy.EnsureCheckedAddressAsync(uri.IdnHost);

        try
        {
            await EnsurePageAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("Donation page WebView2 failed to initialize.", ex);
            StatusText.Text = aboutPage
                ? "The About page could not start. The WebView2 Runtime may be missing."
                : "The donation page could not start. The WebView2 Runtime may be missing.";
            if (!IsVisible)
            {
                Show();
            }

            return false;
        }

        if (_closed || PageView.CoreWebView2 is null)
        {
            return false;
        }

        _allowedUrl = safe;
        StatusText.Text = aboutPage
            ? "About page. Later redirects stay closed until this app has checked them."
            : "Donation page. Later redirects stay closed until this app has checked them.";
        if (!IsVisible)
        {
            Show();
        }
        else
        {
            Activate();
        }

        PageView.CoreWebView2.Navigate(safe);
        return true;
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

    private void PinHost(Uri uri, IPAddress address)
    {
        _proxy.Pin(uri.IdnHost, address);
        _proxy.Pin(uri.Host, address);
        _proxy.Pin(uri.DnsSafeHost, address);
    }

    private async Task EnsurePageAsync()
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
        var folder = DonationPagePolicy.UserDataFolder();
        System.IO.Directory.CreateDirectory(folder);

        var environment = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: folder,
            options: new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = DonationPagePolicy.BrowserArguments(_proxy.Port),
                AreBrowserExtensionsEnabled = false,
                ExclusiveUserDataFolderAccess = true
            });

        await PageView.EnsureCoreWebView2Async(environment);

        if (_closed)
        {
            return;
        }

        var core = PageView.CoreWebView2
                   ?? throw new InvalidOperationException("Donation page WebView2 core missing after init.");

        ApplyLockedSettings(core);
        if (!_guardsAttached)
        {
            AttachGuards(core);
            _guardsAttached = true;
        }

        _ready = true;
        AppLog.Info("Donation page WebView2 initialized in " + DonationPagePolicy.UserDataFolderName + ".");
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
            AppLog.Warn("Donation page could not set profile autofill flags: " + ex.Message);
        }
    }

    private void AttachGuards(CoreWebView2 core)
    {
        core.NavigationStarting += OnNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.NavigationCompleted += OnNavigationCompleted;
        core.SourceChanged += OnSourceChanged;
        core.FrameNavigationCompleted += OnFrameNavigationCompleted;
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
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (DonationPagePolicy.IsBlankPage(e.Uri))
        {
            return;
        }

        if (DonationPagePolicy.SameDocument(e.Uri, _allowedUrl)
            && DonationPagePolicy.RedirectMayStayOpen(e.Uri, _hostMayOpen))
        {
            return;
        }

        e.Cancel = true;
        var generation = ++_checkGeneration;
        _ = CheckAndNavigateAsync(e.Uri, generation);
    }

    private async Task CheckAndNavigateAsync(string url, int generation)
    {
        if (_closed)
        {
            return;
        }

        if (!DonationPagePolicy.IsAllowedDocumentUrl(url) || !DonationLinks.TryNormalize(url, out var safe))
        {
            StatusText.Text = "That page stayed closed because the address is not an https page this window can open.";
            AppLog.Warn("Blocked a donation page navigation that is not an allowed https address.");
            return;
        }

        if (!_hostMayOpen(safe))
        {
            StatusText.Text = DonationLinks.UnexpectedHostDetail;
            _onUnexpectedHost?.Invoke(safe, _aboutPage);
            AppLog.Warn("Blocked a donation page navigation to an unexpected host.");
            return;
        }

        var selected = await DonationLinks.CheckAndSelectPublicAddressAsync(safe);
        if (generation != _checkGeneration || _closed)
        {
            return;
        }

        if (selected.Check != DonationLinks.PublicAddressCheck.Public
            || selected.Address is null
            || DonationLinks.IsNonPublicAddress(selected.Address))
        {
            StatusText.Text = selected.Check == DonationLinks.PublicAddressCheck.LookupFailed
                ? DonationLinks.LookupFailedDetail
                : DonationLinks.PrivateNetworkDetail;
            _onBlocked?.Invoke(safe, selected.Check, _aboutPage);
            return;
        }

        if (!_hostMayOpen(safe) || !Uri.TryCreate(safe, UriKind.Absolute, out var uri))
        {
            StatusText.Text = DonationLinks.UnexpectedHostDetail;
            _onUnexpectedHost?.Invoke(safe, _aboutPage);
            return;
        }

        PinHost(uri, selected.Address);
        _ = _proxy.EnsureCheckedAddressAsync(uri.IdnHost);
        _allowedUrl = safe;
        PageView.CoreWebView2?.Navigate(safe);
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (DonationPagePolicy.IsBlankPage(e.Uri))
        {
            return;
        }

        if (!DonationPagePolicy.RedirectMayStayOpen(e.Uri, _hostMayOpen))
        {
            e.Cancel = true;
            AppLog.Warn("Blocked a donation page frame navigation.");
            if (!_hostMayOpen(e.Uri))
            {
                StatusText.Text = DonationLinks.UnexpectedHostDetail;
                _onUnexpectedHost?.Invoke(e.Uri, _aboutPage);
            }

            return;
        }

        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var frameUri)
            && string.Equals(frameUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(frameUri.IdnHost))
        {
            if (_proxy.TryGetCheckedAddress(frameUri.IdnHost, out var pinned)
                || _proxy.TryGetCheckedAddress(frameUri.Host, out pinned))
            {
                if (DonationLinks.IsNonPublicAddress(pinned))
                {
                    e.Cancel = true;
                    AppLog.Warn("Blocked a donation page frame whose checked address is private or local.");
                }

                return;
            }

            // Start the public-address check now. The frame connection waits for it and then uses the checked address.
            _ = PinFrameHostAsync(frameUri);
        }
    }

    private async Task PinFrameHostAsync(Uri frameUri)
    {
        if (_closed || string.IsNullOrWhiteSpace(frameUri.IdnHost))
        {
            return;
        }

        var address = await _proxy.EnsureCheckedAddressAsync(frameUri.IdnHost).ConfigureAwait(true);
        if (_closed || address is null || DonationLinks.IsNonPublicAddress(address))
        {
            return;
        }

        _proxy.Pin(frameUri.IdnHost, address);
        _proxy.Pin(frameUri.Host, address);
        _proxy.Pin(frameUri.DnsSafeHost, address);
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_closed || !Uri.TryCreate(e.Request?.Uri, UriKind.Absolute, out var uri))
        {
            return;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(uri.IdnHost))
        {
            return;
        }

        if (_proxy.TryGetCheckedAddress(uri.IdnHost, out var pinned)
            || _proxy.TryGetCheckedAddress(uri.Host, out pinned))
        {
            if (DonationLinks.IsNonPublicAddress(pinned))
            {
                e.Response = PageView.CoreWebView2?.Environment.CreateWebResourceResponse(
                    null,
                    403,
                    "Blocked",
                    "Content-Type: text/plain");
            }

            return;
        }

        var deferral = e.GetDeferral();
        _ = PinResourceHostAsync(uri, e, deferral);
    }

    private async Task PinResourceHostAsync(
        Uri uri,
        CoreWebView2WebResourceRequestedEventArgs e,
        CoreWebView2Deferral deferral)
    {
        try
        {
            var address = await _proxy.EnsureCheckedAddressAsync(uri.IdnHost).ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            if (address is null || DonationLinks.IsNonPublicAddress(address))
            {
                e.Response = PageView.CoreWebView2?.Environment.CreateWebResourceResponse(
                    null,
                    403,
                    "Blocked",
                    "Content-Type: text/plain");
                return;
            }

            _proxy.Pin(uri.IdnHost, address);
            _proxy.Pin(uri.Host, address);
            _proxy.Pin(uri.DnsSafeHost, address);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Donation page resource check failed: " + ex.Message);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        CloseIfLandedOutside(PageView.CoreWebView2?.Source);
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        CloseIfLandedOutside(PageView.CoreWebView2?.Source);
    }

    private void OnFrameNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        CloseIfLandedOutside(PageView.CoreWebView2?.Source);
    }

    private void CloseIfLandedOutside(string? source)
    {
        if (_closed || !DonationPagePolicy.LandedPageMustClose(source, _hostMayOpen))
        {
            return;
        }

        StatusText.Text = DonationLinks.UnexpectedHostDetail;
        _onUnexpectedHost?.Invoke(source ?? string.Empty, _aboutPage);
        AppLog.Warn("Closed a donation page that landed on an unexpected host.");
        _allowedUrl = null;
        PageView.CoreWebView2?.Navigate("about:blank");
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (string.IsNullOrWhiteSpace(e.Uri))
        {
            return;
        }

        var generation = ++_checkGeneration;
        _ = CheckAndNavigateAsync(e.Uri, generation);
    }

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
    }

    private static void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        AppLog.Warn("Cancelled a donation page download.");
    }

    private static void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        e.Handled = true;
    }

    private static void OnScriptDialogOpening(object? sender, CoreWebView2ScriptDialogOpeningEventArgs e)
    {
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

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        try
        {
            PageView.Dispose();
        }
        catch
        {
            // The control may already be gone.
        }

        _proxy.Dispose();
    }
}
