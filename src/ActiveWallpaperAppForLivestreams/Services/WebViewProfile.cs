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

    internal const string ClearCueDetail = "It will be cleared the next time the app starts.";

    /// <summary>
    /// Delete <paramref name="folder"/> when it is the WebView2 directory and not a link.
    /// A missing folder counts as already cleared.
    /// </summary>
    internal static bool TryDeleteUserData(string? folder, out string detail)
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

        if (!string.Equals(Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), FolderName, StringComparison.OrdinalIgnoreCase))
        {
            detail = "Refusing to delete a folder that is not WebView2.";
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
