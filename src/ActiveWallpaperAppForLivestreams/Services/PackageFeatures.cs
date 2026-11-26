namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Sideload builds keep project donation and About links. Define <c>STORE_BUILD</c> to compile them out.
/// </summary>
internal static class PackageFeatures
{
#if STORE_BUILD
    internal const bool DonationsEnabled = false;
#else
    internal const bool DonationsEnabled = true;
#endif
}
