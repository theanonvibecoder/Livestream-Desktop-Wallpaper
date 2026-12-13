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

    internal const string ClearCueDetail = "Playback data, per-screen playback data, and live chat data will be cleared the next time the app starts.";

    internal const string ScreenFolderPrefix = "WebView2Screen";

    /// <summary>
    /// Delete the wallpaper WebView2 folder, the live chat WebView2Chat folder,
    /// and the per-screen WebView2Screen folders beside the playback folder.
    /// All must clear before the next-start flag can be turned off.
    /// </summary>
    internal static bool TryClearBrowserData(string? wallpaperFolder, string? chatFolder, out string detail)
    {
        var wallpaperCleared = TryDeleteUserData(wallpaperFolder, out var wallpaperDetail);
        var chatCleared = TryDeleteNamedUserData(chatFolder, LiveChatPolicy.UserDataFolderName, out var chatDetail);
        var screensCleared = TryDeleteScreenFolders(wallpaperFolder, out var screenDetail);
        detail = wallpaperDetail + " " + chatDetail + " " + screenDetail;
        return wallpaperCleared && chatCleared && screensCleared;
    }

    /// <summary>
    /// Delete only the per-screen playback folders that belong to this app.
    /// Other folders in the same parent stay in place.
    /// </summary>
    internal static bool TryDeleteScreenFolders(string? wallpaperFolder, out string detail)
    {
        if (string.IsNullOrWhiteSpace(wallpaperFolder))
        {
            detail = "Per-screen playback folders were not checked.";
            return false;
        }

        string parent;
        try
        {
            var full = Path.GetFullPath(wallpaperFolder);
            if (!string.Equals(
                    Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    FolderName,
                    StringComparison.OrdinalIgnoreCase))
            {
                detail = "Refusing to clear per-screen folders beside a folder that is not " + FolderName + ".";
                return false;
            }

            parent = Path.GetDirectoryName(full) ?? string.Empty;
        }
        catch (Exception ex)
        {
            detail = "Could not clear per-screen playback data: " + ex.Message;
            return false;
        }

        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
        {
            detail = "Per-screen playback folders were already gone.";
            return true;
        }

        string[] children;
        try
        {
            children = Directory.GetDirectories(parent);
        }
        catch (Exception ex)
        {
            detail = "Could not clear per-screen playback data: " + ex.Message;
            return false;
        }

        var cleared = 0;
        foreach (var child in children)
        {
            var name = Path.GetFileName(child.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!IsScreenFolderName(name))
            {
                continue;
            }

            if (!TryDeleteNamedUserData(child, name, out var childDetail))
            {
                detail = childDetail;
                return false;
            }

            cleared++;
        }

        detail = cleared == 0
            ? "Per-screen playback folders were already gone."
            : "Cleared per-screen playback data.";
        return true;
    }

    internal static bool IsScreenFolderName(string? name)
    {
        if (string.IsNullOrEmpty(name)
            || !name.StartsWith(ScreenFolderPrefix, StringComparison.OrdinalIgnoreCase)
            || name.Length <= ScreenFolderPrefix.Length)
        {
            return false;
        }

        for (var i = ScreenFolderPrefix.Length; i < name.Length; i++)
        {
            if (!char.IsLetterOrDigit(name[i]))
            {
                return false;
            }
        }

        return true;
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
