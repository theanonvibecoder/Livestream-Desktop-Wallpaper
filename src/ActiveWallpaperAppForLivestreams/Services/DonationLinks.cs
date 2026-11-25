using System.Net;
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
    internal static string? MenuText(Models.CatalogStream? stream, bool noLiveStream)
    {
        if (noLiveStream || stream is null || !TryNormalize(stream.DonationUrl, out _))
        {
            return null;
        }

        if (stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(stream.Name) ? "this project" : stream.Name.Trim();
        return "Donate to " + name;
    }
}
