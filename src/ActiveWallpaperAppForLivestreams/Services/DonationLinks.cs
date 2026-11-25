namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A catalog donation link must be an https address on the default port, with a real host,
/// no user name or password, and no loopback target. The catalog is the only source.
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
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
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
            || uri.IsLoopback)
        {
            return false;
        }

        url = trimmed;
        return true;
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
