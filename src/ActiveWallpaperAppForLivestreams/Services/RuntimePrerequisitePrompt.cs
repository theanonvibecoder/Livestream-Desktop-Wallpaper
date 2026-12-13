using Microsoft.Web.WebView2.Core;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Names a missing runtime and where to install it. The app does not download or install runtimes.
/// A framework-dependent launch cannot show this text when the .NET 8 Desktop Runtime is absent,
/// because managed code has not started. Install checks cover that case.
/// </summary>
internal static class RuntimePrerequisitePrompt
{
    internal const string DesktopRuntimeName = ".NET 8 Desktop Runtime";
    internal const string WebView2RuntimeName = "Microsoft Edge WebView2 Runtime";
    internal const string DesktopRuntimeDownloadUrl = "https://dotnet.microsoft.com/download/dotnet/8.0";
    internal const string WebView2DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    internal static string DesktopRuntimeMissingMessage =>
        "The " + DesktopRuntimeName + " is missing.\n\n" +
        "Install the x64 " + DesktopRuntimeName + " from:\n" +
        DesktopRuntimeDownloadUrl + "\n\n" +
        AppVersion.ProductName + " does not download or install it.\n" +
        "A self-contained copy includes this runtime and still needs the " + WebView2RuntimeName + ".";

    internal static string WebView2MissingMessage =>
        "The " + WebView2RuntimeName + " is missing.\n\n" +
        "Install the Evergreen " + WebView2RuntimeName + " from:\n" +
        WebView2DownloadUrl + "\n\n" +
        AppVersion.ProductName + " does not download or install it.";

    internal static bool IsWebView2RuntimeAvailable()
    {
        try
        {
            var version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            return !string.IsNullOrWhiteSpace(version);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }
}
