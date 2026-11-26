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
    /// An IP literal that is not a public unicast address. DNS names are left to the catalog;
    /// this does not resolve them.
    /// </summary>
    private static bool IsNonPublicIpAddress(Uri uri)
    {
        if (!IPAddress.TryParse(uri.IdnHost, out var address))
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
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

    /// <summary>One probe of a page. TransportFailed means the check itself did not finish.</summary>
    internal readonly record struct DonationProbe(int StatusCode, string? Body, bool TransportFailed);

    private static readonly HttpClient ProbeHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        UseCookies = false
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
        if (!IsHardDenial(direct))
        {
            return donation;
        }

        var home = SiteHome(donation);
        var withReferrer = await fetch(donation, home ?? donation, cancellationToken).ConfigureAwait(false);
        var candidates = LandingCandidates(donation, aboutUrl);
        if (candidates.Count == 0)
        {
            return donation;
        }

        if (PageReached(withReferrer))
        {
            foreach (var candidate in candidates)
            {
                var probe = await fetch(candidate, null, cancellationToken).ConfigureAwait(false);
                if (!IsHardDenial(probe))
                {
                    return candidate;
                }
            }

            return candidates[0];
        }

        foreach (var candidate in candidates)
        {
            var probe = await fetch(candidate, null, cancellationToken).ConfigureAwait(false);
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

        try
        {
            for (var hop = 0; hop < 5; hop++)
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
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.IO.IOException)
        {
            return new DonationProbe(0, null, true);
        }

        return new DonationProbe(0, null, true);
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
