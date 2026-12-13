using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A catalog donation link must be an https address on the default port, with a real host,
/// no user name or password, and no local address. The catalog is the only source.
/// A missing or rejected link stays hidden.
/// </summary>
internal static class DonationLinks
{
    internal static bool TryNormalize(string? raw, out string url)
    {
        url = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        foreach (var ch in trimmed)
        {
            // A backslash is a different path to the shell than the URI parser, which rewrites it.
            if (char.IsWhiteSpace(ch) || char.IsControl(ch) || ch == '\\')
            {
                return false;
            }
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || string.IsNullOrEmpty(uri.Host)
            || !uri.IsDefaultPort
            || uri.IsLoopback
            || IsNonPublicIpAddress(uri))
        {
            return false;
        }

        url = trimmed;
        return true;
    }

    /// <summary>
    /// An IP literal that is not a public unicast address. Names are checked when the probe connects.
    /// </summary>
    private static bool IsNonPublicIpAddress(Uri uri)
    {
        if (!IPAddress.TryParse(uri.IdnHost, out var address))
        {
            return false;
        }

        return IsNonPublicAddress(address);
    }

    /// <summary>True for loopback, private, link-local, CGNAT, multicast, and unique-local addresses.</summary>
    internal static bool IsNonPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            if (bytes[0] is 0 or 10 or 127)
            {
                return true;
            }

            if (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
            {
                return true;
            }

            if (bytes[0] == 169 && bytes[1] == 254)
            {
                return true;
            }

            if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            {
                return true;
            }

            if (bytes[0] == 192 && bytes[1] == 168)
            {
                return true;
            }

            return bytes[0] >= 224;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return true;
        }

        if (address.IsIPv6LinkLocal
            || address.IsIPv6SiteLocal
            || address.IsIPv6Multicast
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.IPv6None))
        {
            return true;
        }

        var ipv6 = address.GetAddressBytes();
        return (ipv6[0] & 0xFE) == 0xFC;
    }

    /// <summary>A public address from the list, or null when every address is non-global or the list is empty.</summary>
    internal static IPAddress? SelectPublicAddress(IReadOnlyList<IPAddress>? addresses)
    {
        if (addresses is null)
        {
            return null;
        }

        foreach (var address in addresses)
        {
            if (!IsNonPublicAddress(address))
            {
                return address;
            }
        }

        return null;
    }

    /// <summary>
    /// A private redirect is skipped. The requested host itself, hop 0, is the one that must not be opened.
    /// </summary>
    internal static bool RequestedHostWasPrivate(int hop, bool privateAddress) =>
        hop == 0 && privateAddress;

    internal const string PrivateNetworkTitle = "Donation page stayed closed";

    internal const string AboutPrivateNetworkTitle = "About page stayed closed";

    internal const string PrivateNetworkDetail = "That link points at a private network.";

    internal const string LookupFailedTitle = "Donation page stayed closed";

    internal const string AboutLookupFailedTitle = "About page stayed closed";

    internal const string LookupFailedDetail = "That name could not be looked up.";

    internal const string UnexpectedHostTitle = "Donation page stayed closed";

    internal const string AboutUnexpectedHostTitle = "About page stayed closed";

    internal const string UnexpectedHostDetail = "That link is not on a catalog host.";

    internal const string ProbeFailedTitle = "Donation page stayed closed";

    internal const string ProbeFailedDetail = "That donation page could not be checked.";

    internal const string TooManyRedirectsTitle = "Donation page stayed closed";

    internal const string TooManyRedirectsDetail = "That link redirected too many times.";

    internal const string InvalidRedirectTitle = "Donation page stayed closed";

    internal const string InvalidRedirectDetail = "That redirect could not be opened.";

    /// <summary>Small limit so a donation redirect loop cannot continue without end.</summary>
    internal const int MaxDonationRedirects = 8;

    internal static string BlockedOpenTitle(bool aboutPage, PublicAddressCheck check) =>
        check == PublicAddressCheck.LookupFailed
            ? (aboutPage ? AboutLookupFailedTitle : LookupFailedTitle)
            : (aboutPage ? AboutPrivateNetworkTitle : PrivateNetworkTitle);

    internal static string UnexpectedHostTitleFor(bool aboutPage) =>
        aboutPage ? AboutUnexpectedHostTitle : UnexpectedHostTitle;

    internal const string UnexpectedHostOverrideCaption = "Allow unexpected donation hosts";

    internal const string UnexpectedHostOverrideWarning =
        "Opening donation and About pages on hosts that are not in the catalog is advised against, because an unexpected host can be opened. Turn this on anyway?";

    /// <summary>
    /// Hosts observed when a catalog About page redirected to another host of the same project.
    /// The live check on 12 Dec 2026 found no such redirect, so this list stays empty.
    /// </summary>
    internal static readonly string[] ObservedAboutRedirectHosts = [];

    /// <summary>
    /// Hosts named by catalog donation and About links. A page may open on one of these hosts
    /// unless the user has allowed unexpected hosts.
    /// </summary>
    internal static HashSet<string> KnownCatalogHosts(IEnumerable<string?> urls)
    {
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in urls)
        {
            if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
            {
                continue;
            }

            hosts.Add(uri.IdnHost);
        }

        foreach (var host in ObservedAboutRedirectHosts)
        {
            if (!string.IsNullOrWhiteSpace(host))
            {
                hosts.Add(host.Trim());
            }
        }

        return hosts;
    }

    /// <summary>
    /// True when this URL may be opened. Unexpected hosts stay closed unless the override is on.
    /// </summary>
    internal static bool HostMayOpen(string? url, IReadOnlySet<string> knownHosts, bool allowUnexpectedHosts)
    {
        if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (allowUnexpectedHosts)
        {
            return true;
        }

        var host = uri.IdnHost;
        if (knownHosts.Contains(host))
        {
            return true;
        }

        var bare = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : "www." + host;
        return knownHosts.Contains(bare);
    }

    internal enum PublicAddressCheck
    {
        Public,
        Private,
        LookupFailed
    }

    /// <summary>Menu caption for the stream that is playing. Null hides the item.</summary>
    internal static string? MenuText(Models.CatalogStream? stream, bool noLiveStream) =>
        DonateMenuText(PackageFeatures.DonationsEnabled, stream, noLiveStream);

    /// <summary>
    /// About caption when this build includes donations, the stream has no donation page, and an about page is known.
    /// Null hides the item, including when Donate is shown.
    /// </summary>
    internal static string? AboutMenuText(Models.CatalogStream? stream, bool noLiveStream) =>
        ProjectAboutMenuText(PackageFeatures.DonationsEnabled, stream, noLiveStream);

    internal static string? DonateMenuText(bool donationsEnabled, Models.CatalogStream? stream, bool noLiveStream)
    {
        if (!donationsEnabled || !IsCatalogPlayback(stream, noLiveStream) || !TryNormalize(stream!.DonationUrl, out _))
        {
            return null;
        }

        return "Donate to " + ProjectName(stream);
    }

    internal static string? ProjectAboutMenuText(bool donationsEnabled, Models.CatalogStream? stream, bool noLiveStream)
    {
        if (!donationsEnabled || !IsCatalogPlayback(stream, noLiveStream) || TryNormalize(stream!.DonationUrl, out _))
        {
            return null;
        }

        if (!TryNormalize(stream.AboutUrl, out _))
        {
            return null;
        }

        return "About " + ProjectName(stream);
    }

    private static bool IsCatalogPlayback(Models.CatalogStream? stream, bool noLiveStream) =>
        !noLiveStream
        && stream is not null
        && !stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal);

    private static string ProjectName(Models.CatalogStream stream) =>
        string.IsNullOrWhiteSpace(stream.Name) ? "this project" : stream.Name.Trim();

    /// <summary>
    /// One probe of a page. TransportFailed means the check itself did not finish.
    /// PrivateNetwork means the requested host resolved only to a non-global address, so it must not be opened.
    /// </summary>
    internal readonly record struct DonationProbe(
        int StatusCode,
        string? Body,
        bool TransportFailed,
        bool PrivateNetwork = false);

    private static readonly HttpClient ProbeHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        UseCookies = false,
        ConnectCallback = ConnectPublicAsync
    })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    /// <summary>
    /// The browser URL for Donate. A direct open that the site refuses, while a visit from the
    /// same site would work, opens a same-site page instead of the blocked donation URL.
    /// A JavaScript browser check is left to the browser. A failed check keeps the donation URL.
    /// </summary>
    internal static Task<string> ResolveBrowserUrlAsync(
        string? donationUrl,
        string? aboutUrl,
        CancellationToken cancellationToken = default) =>
        ResolveBrowserUrlAsync(donationUrl, aboutUrl, FetchProbeAsync, cancellationToken);

    internal static async Task<string> ResolveBrowserUrlAsync(
        string? donationUrl,
        string? aboutUrl,
        Func<string, string?, CancellationToken, Task<DonationProbe>> fetch,
        CancellationToken cancellationToken)
    {
        if (!TryNormalize(donationUrl, out var donation))
        {
            return string.Empty;
        }

        var direct = await fetch(donation, null, cancellationToken).ConfigureAwait(false);
        if (direct.PrivateNetwork)
        {
            return string.Empty;
        }

        if (!IsHardDenial(direct))
        {
            return donation;
        }

        var home = SiteHome(donation);
        var withReferrer = await fetch(donation, home ?? donation, cancellationToken).ConfigureAwait(false);
        if (withReferrer.PrivateNetwork)
        {
            return string.Empty;
        }
        var candidates = LandingCandidates(donation, aboutUrl);
        if (candidates.Count == 0)
        {
            return donation;
        }

        if (PageReached(withReferrer))
        {
            string? denied = null;
            foreach (var candidate in candidates)
            {
                var probe = await fetch(candidate, null, cancellationToken).ConfigureAwait(false);
                if (probe.PrivateNetwork)
                {
                    continue;
                }

                if (!IsHardDenial(probe))
                {
                    return candidate;
                }

                denied ??= candidate;
            }

            return denied ?? donation;
        }

        foreach (var candidate in candidates)
        {
            var probe = await fetch(candidate, null, cancellationToken).ConfigureAwait(false);
            if (probe.PrivateNetwork)
            {
                continue;
            }

            if (PageReached(probe))
            {
                return candidate;
            }
        }

        return donation;
    }

    /// <summary>
    /// Same-site about page, then the site home, then the parent path, then an about page on another site.
    /// The donation URL itself is left out. Every entry has already passed <see cref="TryNormalize"/>.
    /// </summary>
    internal static IReadOnlyList<string> LandingCandidates(string donationUrl, string? aboutUrl)
    {
        if (!TryNormalize(donationUrl, out var donation))
        {
            return Array.Empty<string>();
        }

        var list = new List<string>();
        Add(UsableAbout(aboutUrl, donation, sameSiteOnly: true));
        Add(SiteHome(donation));
        Add(ParentPage(donation));
        Add(UsableAbout(aboutUrl, donation, sameSiteOnly: false));
        return list;

        void Add(string? candidate)
        {
            if (string.IsNullOrEmpty(candidate))
            {
                return;
            }

            if (list.Any(existing => SamePage(existing, candidate)))
            {
                return;
            }

            list.Add(candidate);
        }
    }

    internal static string? SiteHome(string url)
    {
        if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var home = uri.GetLeftPart(UriPartial.Authority) + "/";
        if (!TryNormalize(home, out var safe) || SamePage(safe, normalized))
        {
            return null;
        }

        return safe;
    }

    /// <summary>The URL with its last path segment removed. Null when that is the URL itself.</summary>
    internal static string? ParentPage(string url)
    {
        if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped).Trim('/');
        if (path.Length == 0)
        {
            return null;
        }

        var slash = path.LastIndexOf('/');
        var parent = slash < 0
            ? uri.GetLeftPart(UriPartial.Authority) + "/"
            : uri.GetLeftPart(UriPartial.Authority) + "/" + path[..slash];
        if (!TryNormalize(parent, out var safe) || SamePage(safe, normalized))
        {
            return null;
        }

        return safe;
    }

    internal static bool SameSite(string left, string right)
    {
        if (!Uri.TryCreate(left, UriKind.Absolute, out var a)
            || !Uri.TryCreate(right, UriKind.Absolute, out var b))
        {
            return false;
        }

        var ha = BareHost(a.IdnHost);
        var hb = BareHost(b.IdnHost);
        return ha.Length > 0
            && (ha == hb
                || ha.EndsWith("." + hb, StringComparison.Ordinal)
                || hb.EndsWith("." + ha, StringComparison.Ordinal));
    }

    internal static bool IsJavaScriptChallenge(string? body) =>
        !string.IsNullOrEmpty(body)
        && (body.Contains("Just a moment", StringComparison.OrdinalIgnoreCase)
            || body.Contains("Checking your browser", StringComparison.OrdinalIgnoreCase)
            || body.Contains("cf-browser-verification", StringComparison.OrdinalIgnoreCase)
            || body.Contains("Enable JavaScript", StringComparison.OrdinalIgnoreCase));

    internal static bool IsHardDenial(DonationProbe probe) =>
        !probe.TransportFailed
        && !IsJavaScriptChallenge(probe.Body)
        && probe.StatusCode is 401 or 403 or 404 or 451;

    internal static bool PageReached(DonationProbe probe) =>
        !probe.TransportFailed
        && !IsHardDenial(probe)
        && probe.StatusCode is >= 200 and <= 299;

    private static string? UsableAbout(string? aboutUrl, string donationUrl, bool sameSiteOnly)
    {
        if (!TryNormalize(aboutUrl, out var about) || SamePage(about, donationUrl))
        {
            return null;
        }

        if (sameSiteOnly && !SameSite(about, donationUrl))
        {
            return null;
        }

        return about;
    }

    private static bool SamePage(string left, string right)
    {
        if (!Uri.TryCreate(left, UriKind.Absolute, out var a)
            || !Uri.TryCreate(right, UriKind.Absolute, out var b))
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        var pathA = a.AbsolutePath.TrimEnd('/');
        var pathB = b.AbsolutePath.TrimEnd('/');
        return string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
            && string.Equals(pathA, pathB, StringComparison.OrdinalIgnoreCase);
    }

    private static string BareHost(string host)
    {
        host = host.Trim().TrimEnd('.').ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    private static async Task<DonationProbe> FetchProbeAsync(
        string url,
        string? referrer,
        CancellationToken cancellationToken)
    {
        if (!TryNormalize(url, out var current))
        {
            return new DonationProbe(0, null, true);
        }

        for (var hop = 0; hop < 5; hop++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                ApplyProbeHeaders(request, referrer);
                using var response = await ProbeHttp
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                var status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    var next = response.Headers.Location;
                    if (next is null)
                    {
                        return new DonationProbe(status, null, false);
                    }

                    if (!next.IsAbsoluteUri)
                    {
                        next = new Uri(new Uri(current), next);
                    }

                    if (!TryNormalize(next.AbsoluteUri, out var safe))
                    {
                        return new DonationProbe(status, null, true);
                    }

                    if (referrer is not null && SameSite(safe, current))
                    {
                        // Keep the same-site referrer while the redirect stays on the site.
                    }
                    else
                    {
                        referrer = null;
                    }

                    current = safe;
                    continue;
                }

                var body = await ReadProbePrefixAsync(response, cancellationToken).ConfigureAwait(false);
                return new DonationProbe(status, body, false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
            {
                // A later hop that points at a private network is skipped. The original page stays.
                // Hop 0 is the page itself, so that one must not be opened.
                return new DonationProbe(0, null, true, RequestedHostWasPrivate(hop, ContainsPrivateAddress(ex)));
            }
        }

        return new DonationProbe(0, null, true);
    }

    /// <summary>
    /// True when this host must stay closed: a private address, a mixed answer, or a lookup that failed.
    /// The browser picks its own address, so a mixed answer is not opened.
    /// </summary>
    internal static Task<bool> HasNonGlobalAddressAsync(string url, CancellationToken cancellationToken = default) =>
        HasNonGlobalAddressAsync(url, ResolveHostAddressesAsync, cancellationToken);

    internal static async Task<bool> HasNonGlobalAddressAsync(
        string url,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        CancellationToken cancellationToken = default) =>
        await ClassifyPublicAddressAsync(url, resolve, cancellationToken).ConfigureAwait(false)
        != PublicAddressCheck.Public;

    internal static Task<PublicAddressCheck> ClassifyPublicAddressAsync(
        string url,
        CancellationToken cancellationToken = default) =>
        ClassifyPublicAddressAsync(url, ResolveHostAddressesAsync, cancellationToken);

    /// <summary>
    /// One lookup used both to accept the host and to choose the address that will be opened.
    /// A private answer, a mixed answer, or a failed lookup returns no address.
    /// </summary>
    internal static Task<(PublicAddressCheck Check, IPAddress? Address)> CheckAndSelectPublicAddressAsync(
        string url,
        CancellationToken cancellationToken = default) =>
        CheckAndSelectPublicAddressAsync(url, ResolveHostAddressesAsync, cancellationToken);

    internal static async Task<(PublicAddressCheck Check, IPAddress? Address)> CheckAndSelectPublicAddressAsync(
        string url,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return (PublicAddressCheck.Private, null);
        }

        try
        {
            var addresses = await resolve(uri.IdnHost, cancellationToken).ConfigureAwait(false);
            if (addresses.Length == 0)
            {
                return (PublicAddressCheck.LookupFailed, null);
            }

            if (addresses.Any(IsNonPublicAddress))
            {
                return (PublicAddressCheck.Private, null);
            }

            var selected = SelectPublicAddress(addresses);
            if (selected is null || IsNonPublicAddress(selected))
            {
                return (PublicAddressCheck.Private, null);
            }

            return (PublicAddressCheck.Public, selected);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or OperationCanceledException)
        {
            return (PublicAddressCheck.LookupFailed, null);
        }
    }

    internal static async Task<PublicAddressCheck> ClassifyPublicAddressAsync(
        string url,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalize(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return PublicAddressCheck.Private;
        }

        try
        {
            var addresses = await resolve(uri.IdnHost, cancellationToken).ConfigureAwait(false);
            if (addresses.Length == 0)
            {
                return PublicAddressCheck.LookupFailed;
            }

            return addresses.Any(IsNonPublicAddress) ? PublicAddressCheck.Private : PublicAddressCheck.Public;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or OperationCanceledException)
        {
            return PublicAddressCheck.LookupFailed;
        }
    }

    internal readonly record struct AboutRedirectResult(string Url, PublicAddressCheck Check, bool HostRefused = false);

    internal enum DonationOpenRefusal
    {
        None,
        Private,
        LookupFailed,
        UnexpectedHost,
        ProbeFailed,
        TooManyRedirects,
        InvalidRedirect
    }

    internal readonly record struct DonationOpenResult(
        string Url,
        PublicAddressCheck Check,
        bool HostRefused,
        DonationOpenRefusal Refusal = DonationOpenRefusal.None);

    internal static (string Title, string Detail) DonationRefusalMessage(DonationOpenResult result) =>
        result.Refusal switch
        {
            DonationOpenRefusal.UnexpectedHost => (UnexpectedHostTitle, UnexpectedHostDetail),
            DonationOpenRefusal.LookupFailed => (LookupFailedTitle, LookupFailedDetail),
            DonationOpenRefusal.ProbeFailed => (ProbeFailedTitle, ProbeFailedDetail),
            DonationOpenRefusal.TooManyRedirects => (TooManyRedirectsTitle, TooManyRedirectsDetail),
            DonationOpenRefusal.InvalidRedirect => (InvalidRedirectTitle, InvalidRedirectDetail),
            DonationOpenRefusal.Private => (PrivateNetworkTitle, PrivateNetworkDetail),
            _ when result.Check == PublicAddressCheck.LookupFailed => (LookupFailedTitle, LookupFailedDetail),
            _ when result.Check == PublicAddressCheck.Private => (PrivateNetworkTitle, PrivateNetworkDetail),
            _ => (ProbeFailedTitle, ProbeFailedDetail)
        };

    /// <summary>
    /// Follow donation redirects in the app. Every hop must resolve only to public addresses,
    /// and every hop must stay on a known catalog host unless unexpected hosts are allowed.
    /// The returned URL is the final hop that passed those checks.
    /// </summary>
    internal static Task<DonationOpenResult> ResolveDonationRedirectsAsync(
        string? donationUrl,
        Func<string, bool> hostMayOpen,
        CancellationToken cancellationToken = default) =>
        ResolveDonationRedirectsAsync(
            donationUrl,
            FetchAboutHopAsync,
            ClassifyPublicAddressAsync,
            hostMayOpen,
            cancellationToken);

    internal static async Task<DonationOpenResult> ResolveDonationRedirectsAsync(
        string? donationUrl,
        Func<string, CancellationToken, Task<AboutRedirectHop>> fetchHop,
        Func<string, CancellationToken, Task<PublicAddressCheck>> classify,
        Func<string, bool> hostMayOpen,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalize(donationUrl, out var current))
        {
            return new DonationOpenResult(
                string.Empty,
                PublicAddressCheck.Private,
                false,
                DonationOpenRefusal.InvalidRedirect);
        }

        var redirects = 0;
        while (true)
        {
            if (!hostMayOpen(current))
            {
                return new DonationOpenResult(
                    string.Empty,
                    PublicAddressCheck.Public,
                    true,
                    DonationOpenRefusal.UnexpectedHost);
            }

            var check = await classify(current, cancellationToken).ConfigureAwait(false);
            if (check != PublicAddressCheck.Public)
            {
                return new DonationOpenResult(
                    string.Empty,
                    check,
                    false,
                    check == PublicAddressCheck.LookupFailed
                        ? DonationOpenRefusal.LookupFailed
                        : DonationOpenRefusal.Private);
            }

            AboutRedirectHop response;
            try
            {
                response = await fetchHop(current, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
            {
                if (ContainsPrivateAddress(ex))
                {
                    return new DonationOpenResult(
                        string.Empty,
                        PublicAddressCheck.Private,
                        false,
                        DonationOpenRefusal.Private);
                }

                return new DonationOpenResult(
                    string.Empty,
                    PublicAddressCheck.Public,
                    false,
                    DonationOpenRefusal.ProbeFailed);
            }

            if (response.Status is not (301 or 302 or 303 or 307 or 308) || string.IsNullOrWhiteSpace(response.Location))
            {
                return new DonationOpenResult(current, PublicAddressCheck.Public, false);
            }

            if (redirects >= MaxDonationRedirects)
            {
                return new DonationOpenResult(
                    string.Empty,
                    PublicAddressCheck.Public,
                    false,
                    DonationOpenRefusal.TooManyRedirects);
            }

            redirects++;

            Uri next;
            try
            {
                if (!Uri.TryCreate(response.Location, UriKind.Absolute, out next!))
                {
                    next = new Uri(new Uri(current), response.Location);
                }
            }
            catch (UriFormatException)
            {
                return new DonationOpenResult(
                    string.Empty,
                    PublicAddressCheck.Public,
                    false,
                    DonationOpenRefusal.InvalidRedirect);
            }

            if (!TryNormalize(next.AbsoluteUri, out current))
            {
                return new DonationOpenResult(
                    string.Empty,
                    PublicAddressCheck.Public,
                    false,
                    DonationOpenRefusal.InvalidRedirect);
            }
        }
    }

    internal readonly record struct AboutRedirectHop(int Status, string? Location);

    /// <summary>
    /// Follow About redirects the same way a donation probe does, and recheck each hop.
    /// An empty URL means a hop was refused.
    /// </summary>
    internal static Task<AboutRedirectResult> ResolveAboutBrowserUrlAsync(
        string? aboutUrl,
        CancellationToken cancellationToken = default) =>
        ResolveAboutBrowserUrlAsync(aboutUrl, FetchAboutHopAsync, ClassifyPublicAddressAsync, cancellationToken);

    /// <summary>
    /// Follow About redirects, and keep a hop closed when its host is outside the catalog
    /// unless <paramref name="hostMayOpen"/> allows it.
    /// </summary>
    internal static Task<AboutRedirectResult> ResolveAboutBrowserUrlAsync(
        string? aboutUrl,
        Func<string, bool> hostMayOpen,
        CancellationToken cancellationToken = default) =>
        ResolveAboutBrowserUrlAsync(
            aboutUrl,
            FetchAboutHopAsync,
            ClassifyPublicAddressAsync,
            hostMayOpen,
            cancellationToken);

    internal static async Task<AboutRedirectResult> ResolveAboutBrowserUrlAsync(
        string? aboutUrl,
        Func<string, CancellationToken, Task<AboutRedirectHop>> fetchHop,
        Func<string, CancellationToken, Task<PublicAddressCheck>> classify,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalize(aboutUrl, out var current))
        {
            return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
        }

        for (var hop = 0; hop < 5; hop++)
        {
            var check = await classify(current, cancellationToken).ConfigureAwait(false);
            if (check != PublicAddressCheck.Public)
            {
                return new AboutRedirectResult(string.Empty, check);
            }

            AboutRedirectHop response;
            try
            {
                response = await fetchHop(current, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
            {
                return new AboutRedirectResult(
                    ContainsPrivateAddress(ex) ? string.Empty : current,
                    ContainsPrivateAddress(ex) ? PublicAddressCheck.Private : PublicAddressCheck.Public);
            }

            if (response.Status is not (301 or 302 or 303 or 307 or 308) || string.IsNullOrWhiteSpace(response.Location))
            {
                return new AboutRedirectResult(current, PublicAddressCheck.Public);
            }

            if (!Uri.TryCreate(response.Location, UriKind.Absolute, out var next))
            {
                next = new Uri(new Uri(current), response.Location);
            }

            if (!TryNormalize(next.AbsoluteUri, out current))
            {
                return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
            }
        }

        return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
    }

    internal static async Task<AboutRedirectResult> ResolveAboutBrowserUrlAsync(
        string? aboutUrl,
        Func<string, CancellationToken, Task<AboutRedirectHop>> fetchHop,
        Func<string, CancellationToken, Task<PublicAddressCheck>> classify,
        Func<string, bool> hostMayOpen,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hostMayOpen);
        if (!TryNormalize(aboutUrl, out var current))
        {
            return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
        }

        for (var hop = 0; hop < 5; hop++)
        {
            if (!hostMayOpen(current))
            {
                return new AboutRedirectResult(string.Empty, PublicAddressCheck.Public, HostRefused: true);
            }

            var check = await classify(current, cancellationToken).ConfigureAwait(false);
            if (check != PublicAddressCheck.Public)
            {
                return new AboutRedirectResult(string.Empty, check);
            }

            AboutRedirectHop response;
            try
            {
                response = await fetchHop(current, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
            {
                return new AboutRedirectResult(
                    ContainsPrivateAddress(ex) ? string.Empty : current,
                    ContainsPrivateAddress(ex) ? PublicAddressCheck.Private : PublicAddressCheck.Public);
            }

            if (response.Status is not (301 or 302 or 303 or 307 or 308) || string.IsNullOrWhiteSpace(response.Location))
            {
                return new AboutRedirectResult(current, PublicAddressCheck.Public);
            }

            Uri next;
            try
            {
                if (!Uri.TryCreate(response.Location, UriKind.Absolute, out next!))
                {
                    next = new Uri(new Uri(current), response.Location);
                }
            }
            catch (UriFormatException)
            {
                return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
            }

            if (!TryNormalize(next.AbsoluteUri, out current))
            {
                return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
            }
        }

        return new AboutRedirectResult(string.Empty, PublicAddressCheck.Private);
    }

    private static async Task<AboutRedirectHop> FetchAboutHopAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await ProbeHttp
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        return new AboutRedirectHop((int)response.StatusCode, response.Headers.Location?.ToString());
    }

    private static async ValueTask<Stream> ConnectPublicAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        IPAddress[] addresses;
        try
        {
            addresses = await ResolveHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            throw new HttpRequestException("Donation host could not be resolved.", ex);
        }

        var selected = SelectPublicAddress(addresses);
        if (selected is null)
        {
            if (addresses.Length > 0)
            {
                throw new DonationPrivateAddressException(host);
            }

            throw new HttpRequestException("Donation host did not resolve.");
        }

        var socket = new Socket(selected.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(selected, context.DnsEndPoint.Port), cancellationToken)
                .ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static Task<IPAddress[]> ResolveHostAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var address))
        {
            return Task.FromResult(new[] { address });
        }

        return Dns.GetHostAddressesAsync(host, cancellationToken);
    }

    private static bool ContainsPrivateAddress(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is DonationPrivateAddressException)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class DonationPrivateAddressException : HttpRequestException
    {
        public DonationPrivateAddressException(string host)
            : base("Donation host " + host + " is not a public address.")
        {
        }
    }

    private static void ApplyProbeHeaders(HttpRequestMessage request, string? referrer)
    {
        request.Headers.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0");
        request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.TryAddWithoutValidation("Upgrade-Insecure-Requests", "1");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Dest", "document");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Mode", "navigate");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-User", "?1");
        if (string.IsNullOrEmpty(referrer))
        {
            request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", "none");
            return;
        }

        request.Headers.TryAddWithoutValidation("Referer", referrer);
        var site = SameSite(request.RequestUri?.AbsoluteUri ?? string.Empty, referrer) ? "same-origin" : "cross-site";
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", site);
    }

    private static async Task<string?> ReadProbePrefixAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[2048];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read == 0 ? null : System.Text.Encoding.UTF8.GetString(buffer, 0, read);
    }
}
