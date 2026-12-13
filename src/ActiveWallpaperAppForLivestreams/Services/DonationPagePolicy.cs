namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Rules for the locked-down donation and About window.
/// The window opens only pages the app has already checked.
/// </summary>
internal static class DonationPagePolicy
{
    internal const string UserDataFolderName = "WebView2Donation";

    internal static string UserDataFolder() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActiveWallpaperAppForLivestreams",
            UserDataFolderName);

    internal static bool IsBlankPage(string? url) =>
        string.Equals(url, "about:blank", StringComparison.OrdinalIgnoreCase);

    internal static bool IsAllowedDocumentUrl(string? url) =>
        IsBlankPage(url) || DonationLinks.TryNormalize(url, out _);

    /// <summary>
    /// A later redirect may stay open only when the host is allowed.
    /// Outside hosts stay closed unless the unexpected-host override says they may open.
    /// </summary>
    internal static bool RedirectMayStayOpen(string? url, Func<string, bool> hostMayOpen) =>
        IsBlankPage(url) || (IsAllowedDocumentUrl(url) && hostMayOpen(url ?? string.Empty));

    /// <summary>A page that finished on a host outside the allowed set must be closed.</summary>
    internal static bool LandedPageMustClose(string? url, Func<string, bool> hostMayOpen) =>
        !IsBlankPage(url) && !RedirectMayStayOpen(url, hostMayOpen);

    /// <summary>Compare navigations without the fragment, which does not change the host.</summary>
    internal static bool SameDocument(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        if (!Uri.TryCreate(left, UriKind.Absolute, out var a) || !Uri.TryCreate(right, UriKind.Absolute, out var b))
        {
            return false;
        }

        return string.Equals(WithoutFragment(a), WithoutFragment(b), StringComparison.OrdinalIgnoreCase);
    }

    internal static string BrowserArguments(int proxyPort) =>
        "--proxy-server=http://127.0.0.1:" + proxyPort.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " --disable-quic";

    /// <summary>
    /// The address the proxy may connect to. A pinned address is used as checked.
    /// A private pin, a private answer, or a failed lookup is refused.
    /// </summary>
    internal static System.Net.IPAddress? ChooseConnectAddress(
        System.Net.IPAddress? pinned,
        System.Net.IPAddress[]? resolved)
    {
        if (pinned is not null)
        {
            return DonationLinks.IsNonPublicAddress(pinned) ? null : pinned;
        }

        if (resolved is null || resolved.Length == 0 || resolved.Any(DonationLinks.IsNonPublicAddress))
        {
            return null;
        }

        var selected = DonationLinks.SelectPublicAddress(resolved);
        if (selected is null || DonationLinks.IsNonPublicAddress(selected))
        {
            return null;
        }

        return selected;
    }

    private static string WithoutFragment(Uri uri)
    {
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        return builder.Uri.AbsoluteUri;
    }
}
