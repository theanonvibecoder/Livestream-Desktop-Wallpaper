using System.IO;
using System.Text.Json;
using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly string _settingsPath;
    private readonly object _gate = new();

    internal static string DefaultFolder =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ActiveWallpaperAppForLivestreams");

    public SettingsService()
    {
        var folder = DefaultFolder;
        Directory.CreateDirectory(folder);
        _settingsPath = Path.Combine(folder, "settings.json");
    }

    public string SettingsPath => _settingsPath;

    /// <summary>One log field. A saved id must not break the line or add a second record.</summary>
    internal static string StreamIdForLog(string? streamId)
    {
        if (string.IsNullOrWhiteSpace(streamId))
        {
            return "-";
        }

        var trimmed = streamId.Trim();
        var buffer = new char[trimmed.Length];
        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            buffer[i] = char.IsControl(ch) || ch is '\u2028' or '\u2029' ? ' ' : ch;
        }

        return new string(buffer);
    }

    /// <summary>True when a non-empty settings.json was present at last Load.</summary>
    public bool HadPersistedSettings { get; private set; }

    /// <summary>True when the last Load found a file it could not use and moved it aside.</summary>
    public bool HadUnreadableSettings { get; private set; }

    /// <summary>How the app version stored in the last readable file compares with this build.</summary>
    internal SettingsAppVersionState LoadedAppVersionState { get; private set; }

    /// <summary>Trimmed app version from the last readable file, or null when the field was absent.</summary>
    internal string? LoadedAppVersion { get; private set; }

    internal enum SettingsAppVersionState
    {
        Missing,
        Current,
        Different
    }

    /// <summary>
    /// A blank field is an older file. Any other text that is not this build is a mismatch.
    /// The saved choices still load; the next save records <paramref name="current"/>.
    /// </summary>
    internal static SettingsAppVersionState ClassifyAppVersion(string? stored, string current)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return SettingsAppVersionState.Missing;
        }

        return string.Equals(stored.Trim(), current.Trim(), StringComparison.Ordinal)
            ? SettingsAppVersionState.Current
            : SettingsAppVersionState.Different;
    }

    /// <summary>Test hook: load and save a specific file.</summary>
    internal SettingsService(string settingsPath)
    {
        var directory = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _settingsPath = settingsPath;
    }

    public AppSettings Load()
    {
        lock (_gate)
        {
            HadPersistedSettings = false;
            HadUnreadableSettings = false;
            LoadedAppVersionState = SettingsAppVersionState.Missing;
            LoadedAppVersion = null;
            try
            {
                if (!File.Exists(_settingsPath))
                {
                    AppLog.Info($"No settings file at {_settingsPath}; using defaults (muted).");
                    return new AppSettings { Muted = true };
                }

                var json = File.ReadAllText(_settingsPath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    AppLog.Warn("Settings file was empty; using defaults.");
                    PreserveUnreadableSettings();
                    return new AppSettings { Muted = true };
                }

                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is null)
                {
                    AppLog.Warn("Settings JSON deserialized to null; using defaults.");
                    PreserveUnreadableSettings();
                    return new AppSettings { Muted = true };
                }

                HadPersistedSettings = true;

                // Normalize obviously bad values.
                if (!string.IsNullOrWhiteSpace(settings.LastUrl))
                {
                    settings.LastUrl = settings.LastUrl.Trim();
                }

                settings.Volume = Math.Clamp(settings.Volume, 0, 100);
                settings.MaxBrightness = WallpaperHost.ClampBrightness(settings.MaxBrightness);
                settings.QuietHoursStartMinutes = QuietHours.Normalize(settings.QuietHoursStartMinutes);
                settings.QuietHoursEndMinutes = QuietHours.Normalize(settings.QuietHoursEndMinutes);
                settings.WallpaperScreenDeviceNames ??= new List<string>();
                var storedPins = settings.PinnedStreamIds?.Count ?? 0;
                settings.PinnedStreamIds = new List<string>();
                settings.RecentStreamIds ??= new List<string>();
                if (settings.LiveChatWidth is double chatWidth && chatWidth < LiveChatPlacement.MinWidth)
                {
                    settings.LiveChatWidth = null;
                }

                if (settings.LiveChatHeight is double chatHeight && chatHeight < LiveChatPlacement.MinHeight)
                {
                    settings.LiveChatHeight = null;
                }
                if (settings.RecentStreamIds.Count > CatalogMenuLayout.MaxRecentStreams)
                {
                    settings.RecentStreamIds = settings.RecentStreamIds
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Take(CatalogMenuLayout.MaxRecentStreams)
                        .ToList();
                }
                NoteLoadedAppVersion(settings);

                AppLog.Info(
                    $"Loaded settings from {_settingsPath} (appVersion={StreamIdForLog(settings.AppVersion)}, versionState={LoadedAppVersionState}, muted={settings.Muted}, volume={settings.Volume}, brightness={settings.MaxBrightness}, quietHours={settings.QuietHoursEnabled}, paused={settings.Paused}, unavailableNotice={settings.ShowUnavailableNotice}, autoFirstAvailable={settings.AutoSwitchToFirstAvailable}, allScreens={settings.WallpaperAllScreens}, clearedPins={storedPins}, noLiveStream={settings.NoLiveStream}, stream={StreamIdForLog(settings.SelectedStreamId)}).");
                if (storedPins > 0)
                {
                    // The lock is already held. Write the cleared list without taking it again.
                    WriteSettings(settings);
                }

                return settings;
            }
            catch (Exception ex)
            {
                AppLog.Error("Failed to load settings; using defaults.", ex);
                PreserveUnreadableSettings();
                return new AppSettings { Muted = true };
            }
        }
    }

    /// <summary>
    /// Move a file we could not parse to settings.json.bad so the next Save cannot erase the only copy.
    /// </summary>
    private void PreserveUnreadableSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return;
            }

            var badPath = _settingsPath + ".bad";
            if (File.Exists(badPath))
            {
                File.Delete(badPath);
            }

            File.Move(_settingsPath, badPath);
            HadUnreadableSettings = true;
            AppLog.Warn($"Moved unreadable settings to {badPath}.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not preserve unreadable settings: {ex.Message}");
        }
    }

    private void NoteLoadedAppVersion(AppSettings settings)
    {
        LoadedAppVersionState = ClassifyAppVersion(settings.AppVersion, AppVersion.Display);
        LoadedAppVersion = LoadedAppVersionState == SettingsAppVersionState.Missing
            ? null
            : settings.AppVersion!.Trim();
        switch (LoadedAppVersionState)
        {
            case SettingsAppVersionState.Missing:
                AppLog.Info(
                    $"Settings file has no app version. Saved choices are kept. The next save records {AppVersion.Display}.");
                break;
            case SettingsAppVersionState.Different:
                AppLog.Warn(
                    $"Settings were saved by {StreamIdForLog(settings.AppVersion)}; this build is {AppVersion.Display}. Saved choices are kept.");
                break;
        }
    }

    /// <summary>
    /// A <c>-NoFirstAvailable</c> install leaves <see cref="FirstAvailablePreference.MarkerFileName"/>
    /// beside settings.json. It applies only when this user has no saved settings yet.
    /// </summary>
    public bool ConsumeNoFirstAvailableMarker()
    {
        lock (_gate)
        {
            var directory = Path.GetDirectoryName(_settingsPath);
            if (string.IsNullOrEmpty(directory))
            {
                return false;
            }

            return FirstAvailablePreference.ConsumeDisableMarker(
                directory,
                HadPersistedSettings || HadUnreadableSettings);
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_gate)
        {
            WriteSettings(settings);
        }
    }

    /// <summary>Caller holds <see cref="_gate"/>.</summary>
    private void WriteSettings(AppSettings settings)
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            settings.AppVersion = AppVersion.Display;
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var temp = _settingsPath + ".tmp";
            var backup = _settingsPath + ".bak";
            File.WriteAllText(temp, json);

            if (File.Exists(_settingsPath))
            {
                File.Replace(temp, _settingsPath, backup, ignoreMetadataErrors: true);
                try { File.Delete(backup); } catch { /* best-effort */ }
            }
            else
            {
                File.Move(temp, _settingsPath);
            }

            // Avoid disk-log spam on mute/pause toggles; Debug is enough for routine saves.
            System.Diagnostics.Debug.WriteLine($"Saved settings to {_settingsPath}.");
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to save settings.", ex);
        }
    }
}
