namespace ActiveWallpaperAppForLivestreams;

/// <summary>Public product name and the display version. Keep the version in sync with repo VERSION and csproj InformationalVersion.</summary>
public static class AppVersion
{
    public const string ProductName = "Livestream Desktop Wallpaper";

    public const string Display = "v0.4.0.10";

    public const string PriceLine = "This app is free.";

    public const string LicenseLine = "Apache License 2.0. See the LICENSE file next to the app.";

    public const string BrowserDataLine =
        "YouTube playback data stays in the WebView2 folder under Local AppData. Live chat data stays in the WebView2Chat folder. Clear browser data on next start in the tray removes both folders the next time the app opens. Show live chat stays off until you turn it on from the leaf tray menu.";

    public const string DonationSafetyLine =
        "A donation link or project About page that points at a private network is left closed. A name that could not be looked up is left closed with its own message. Only catalog hosts open unless Allow unexpected donation hosts is on.";

    public const string AboutTitle = "About " + ProductName;
}
