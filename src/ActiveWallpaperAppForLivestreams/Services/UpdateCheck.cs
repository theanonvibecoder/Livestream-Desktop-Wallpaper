using System.Diagnostics;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Update lookup for the Version Updates button. Nothing here runs at startup or on a timer.
/// This build has no Itch version feed, so the check does not guess a host.
/// </summary>
internal static class UpdateCheck
{
    internal const string MenuCaption = "Check for updates…";

    internal const string WindowTitle = "Version Updates";

    internal const string CheckButtonCaption = "Check For Updates";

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

    internal static string VersionLine(string version) => "This copy is " + version + ".";

    /// <summary>Shown after the button click. Opening the window does not check.</summary>
    internal static string CheckResult() =>
        OffersStorePage
            ? "Opened Microsoft Store updates."
            : "No update page is set for this copy.";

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
