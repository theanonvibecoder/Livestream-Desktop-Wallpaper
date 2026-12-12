using System.IO;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// The WebView2 user-data folder. YouTube can store playback data there. The tray arms a clear
/// for the next start, after the browser process has exited. Nothing is deleted just by opening the menu.
/// </summary>
internal static class WebViewProfile
{
    internal const string FolderName = "WebView2";

    internal const string ClearOnNextStartCaption = "Clear browser data on next start";

    internal const string ClearCueTitle = "Browser data";

    internal const string ClearCueDetail = "Playback data and live chat data will be cleared the next time the app starts.";

    /// <summary>
    /// Delete the wallpaper WebView2 folder and the live chat WebView2Chat folder.
    /// Both must clear before the next-start flag can be turned off.
    /// </summary>
    internal static bool TryClearBrowserData(string? wallpaperFolder, string? chatFolder, out string detail)
    {
        var wallpaperCleared = TryDeleteUserData(wallpaperFolder, out var wallpaperDetail);
        var chatCleared = TryDeleteNamedUserData(chatFolder, LiveChatPolicy.UserDataFolderName, out var chatDetail);
        detail = wallpaperDetail + " " + chatDetail;
        return wallpaperCleared && chatCleared;
    }

    /// <summary>
    /// Delete <paramref name="folder"/> when it is the WebView2 directory and not a link.
    /// A missing folder counts as already cleared.
    /// </summary>
    internal static bool TryDeleteUserData(string? folder, out string detail) =>
        TryDeleteNamedUserData(folder, FolderName, out detail);

    private static bool TryDeleteNamedUserData(string? folder, string expectedName, out string detail)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            detail = "WebView data folder was not set.";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(folder);
        }
        catch (Exception ex)
        {
            detail = "Could not clear WebView browser data: " + ex.Message;
            return false;
        }

        if (!string.Equals(Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), expectedName, StringComparison.OrdinalIgnoreCase))
        {
            detail = "Refusing to delete a folder that is not " + expectedName + ".";
            return false;
        }

        if (!Directory.Exists(full))
        {
            detail = "WebView data folder was already gone.";
            return true;
        }

        try
        {
            var attributes = File.GetAttributes(full);
            if ((attributes & FileAttributes.ReparsePoint) != 0
                || WindowsUninstall.ContainsDirectoryReparsePoint(full))
            {
                detail = "Left WebView data in place because the folder is a link.";
                return false;
            }
        }
        catch (Exception ex)
        {
            detail = "Could not clear WebView browser data: " + ex.Message;
            return false;
        }

        try
        {
            Directory.Delete(full, recursive: true);
            detail = "Cleared WebView browser data.";
            return true;
        }
        catch (Exception ex)
        {
            detail = "Could not clear WebView browser data: " + ex.Message;
            return false;
        }
    }
}
