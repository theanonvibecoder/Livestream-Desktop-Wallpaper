using System.IO;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>The local privacy policy installed next to the app. Nothing here opens a remote address.</summary>
internal static class PrivacyPolicyFile
{
    internal const string FileName = "privacy-policy.txt";

    internal static string InstalledPath(string baseDirectory) =>
        Path.Combine(baseDirectory, FileName);

    internal static string? FindLocalPath(string baseDirectory)
    {
        var installed = InstalledPath(baseDirectory);
        if (File.Exists(installed))
        {
            return installed;
        }

        var besideDocs = Path.Combine(baseDirectory, "docs", FileName);
        return File.Exists(besideDocs) ? besideDocs : null;
    }

    internal static string ReadForAbout(string baseDirectory)
    {
        var path = FindLocalPath(baseDirectory);
        if (path is null)
        {
            return "The privacy policy file is not next to this app.";
        }

        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "The privacy policy file could not be read.";
        }
    }

    internal static bool IsLocalPolicyPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        var name = Path.GetFileName(path);
        return string.Equals(name, FileName, StringComparison.OrdinalIgnoreCase)
            && !path.Contains("://", StringComparison.Ordinal);
    }
}
