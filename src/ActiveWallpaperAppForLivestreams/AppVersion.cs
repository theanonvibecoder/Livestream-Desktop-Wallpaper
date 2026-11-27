namespace ActiveWallpaperAppForLivestreams;

/// <summary>Public product name and the display version. Keep the version in sync with repo VERSION and csproj InformationalVersion.</summary>
public static class AppVersion
{
    public const string ProductName = "Livestream Desktop Wallpaper";

    public const string Display = "v0.3.0.14";

    public const string PriceLine = "This app is free.";

    public const string LicenseLine = "Apache License 2.0. See the LICENSE file next to the app.";

    public const string BrowserDataLine =
        "YouTube playback data stays in the WebView2 folder under Local AppData. Clear browser data on next start in the tray removes that folder the next time the app opens.";

    public const string DonationSafetyLine =
        "A donation link that points at a private network is left closed.";

    public const string AboutTitle = "About " + ProductName;
}
