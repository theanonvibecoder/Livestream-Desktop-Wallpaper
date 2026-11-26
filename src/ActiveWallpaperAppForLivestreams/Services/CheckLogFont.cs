namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// IBM Plex Mono, a Google Font, embedded so the checks log does not download it.
/// </summary>
internal static class CheckLogFont
{
    internal const string FamilyName = "IBM Plex Mono";

    internal const string ResourcePath = "Fonts/IBMPlexMono-Regular.ttf";

    internal static System.Windows.Media.FontFamily Create()
    {
        // Unit tests have no WPF Application yet, so pack:// is not a known scheme.
        if (!UriParser.IsKnownScheme("pack"))
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        }

        return new System.Windows.Media.FontFamily(
            new Uri("pack://application:,,,/", UriKind.Absolute),
            "./Fonts/#" + FamilyName);
    }
}
