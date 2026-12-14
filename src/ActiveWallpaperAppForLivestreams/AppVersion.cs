namespace ActiveWallpaperAppForLivestreams;

/// <summary>Public product name and the display version. Keep the version in sync with repo VERSION and csproj InformationalVersion.</summary>
public static class AppVersion
{
    public const string ProductName = "Livestream Desktop Wallpaper";

    public const string Display = "v0.4.0.23";

    public const string PriceLine = "This app is free.";

    public const string LicenseLine = "Apache License 2.0. See the LICENSE file next to the app.";

    public const string BrowserDataLine =
        "YouTube playback data stays in the WebView2 folder under Local AppData. Per-screen playback data stays in the WebView2Screen folders. Live chat data stays in the WebView2Chat folder. Clear browser data on next start in the tray removes the playback folder, the per-screen playback folders, and the live chat folder the next time the app opens. Show live chat stays off until you turn it on from the leaf tray menu. While chat is open, that item reads Hide live chat.";

    public const string DonationSafetyLine =
        "A donation link or project About page that points at a private network is left closed, and the title says Donation page stayed closed or About page stayed closed. A name that could not be looked up is left closed with its own message. Only catalog hosts open unless Allow unexpected donation hosts is on. A host outside the catalog stays closed, and a later redirect stays closed until this app has checked it. After the public-address check, the page is opened by its host name so the certificate is checked for that name. The connection uses the public address already checked for that name. A name with no saved address is looked up again, and a private or local address stays closed.";

    public const string UninstallKeepsSettingsLine =
        "Uninstall keeps settings, the availability log, and pre-recorded links unless Purge is used.";

    public const string AboutTitle = "About " + ProductName;
}
