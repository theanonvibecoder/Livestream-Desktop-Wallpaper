using System.IO;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Auto-switch to the first live catalog stream is on unless install wrote a marker
/// before the first settings file, or the user turned it off.
/// </summary>
internal static class FirstAvailablePreference
{
    internal const string MarkerFileName = "no-first-available";
    internal const string DisableArgument = "--no-first-available";
    internal const string DisableArgumentSlash = "/no-first-available";

    internal static bool IsDisableRequest(IEnumerable<string>? args)
    {
        if (args is null)
        {
            return false;
        }

        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            var trimmed = arg.Trim();
            if (trimmed.Equals(DisableArgument, StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals(DisableArgumentSlash, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Leaves a marker for the first launch. An existing settings file is left alone
    /// so a later install does not undo the saved preference.
    /// </summary>
    internal static bool WriteDisableMarker(string settingsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsDirectory);
        Directory.CreateDirectory(settingsDirectory);
        if (File.Exists(Path.Combine(settingsDirectory, "settings.json")))
        {
            return false;
        }

        File.WriteAllText(Path.Combine(settingsDirectory, MarkerFileName), string.Empty);
        return true;
    }

    /// <summary>
    /// True when this launch should start with auto-switch off. The marker is removed
    /// either way, so the next launch keeps whatever settings.json saved.
    /// </summary>
    internal static bool ConsumeDisableMarker(string settingsDirectory, bool settingsAlreadyEstablished)
    {
        if (string.IsNullOrWhiteSpace(settingsDirectory))
        {
            return false;
        }

        var marker = Path.Combine(settingsDirectory, MarkerFileName);
        var present = File.Exists(marker);
        if (present)
        {
            try
            {
                File.Delete(marker);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not remove the first-available install marker: {ex.Message}");
            }
        }

        return present && !settingsAlreadyEstablished;
    }
}
