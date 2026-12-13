namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A preview of the current wallpaper picture, held in memory while the next stream loads.
/// The capture is a still image. It is not written to disk and it is not a saved video.
/// </summary>
internal static class HeldPicture
{
    internal static bool CanHold(long previewBytes) => previewBytes > 32;

    internal static bool ShouldHoldWhileLoading(string? destination, bool alreadyHolding) =>
        !alreadyHolding && YouTubeUrlHelper.ShellShowsLoading(destination);

    internal static bool ShouldReleaseForDestination(string? destination) =>
        !YouTubeUrlHelper.ShellShowsLoading(destination);
}
