using System.Diagnostics;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Update lookup for a click on the tray item. Nothing here runs at startup or on a timer.
/// This build has no Itch version feed, so the check does not guess a host.
/// </summary>
internal static class UpdateCheck
{
    internal const string MenuCaption = "Check for updates…";

    internal const string StoreUpdatesUri = "ms-windows-store://downloadsandupdates";

    /// <summary>Empty on purpose. A guessed Itch page would be contacted only if this were set.</summary>
    internal const string ItchFeed = "";

    internal static bool ContactsNetwork => !string.IsNullOrEmpty(ItchFeed);

    /// <summary>
    /// The Store updates page only belongs on a build compiled as the Store package.
    /// An unsigned or portable copy would not be updated by that page.
    /// </summary>
    internal static bool OffersStorePage
    {
        get
        {
#if STORE_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    internal static string Message(string version)
    {
        var text = "This is " + version
            + ". It does not look for an Itch or Store update until you ask. This build has no Itch version feed, so nothing is contacted.";
        return OffersStorePage
            ? text + " Open Microsoft Store updates to let the Store check this copy."
            : text + " This copy is not the Microsoft Store build, so that page is not offered.";
    }

    internal static bool TryOpenStoreUpdates(out string? error)
    {
        try
        {
            Process.Start(new ProcessStartInfo(StoreUpdatesUri) { UseShellExecute = true });
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            AppLog.Warn($"Store updates page did not open: {ex.Message}");
            return false;
        }
    }
}
