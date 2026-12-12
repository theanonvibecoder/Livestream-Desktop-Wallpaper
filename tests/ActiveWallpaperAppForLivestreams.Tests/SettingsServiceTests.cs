using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class SettingsServiceTests
{
    [Fact]
    public void StreamIdForLog_KeepsTheIdOnOneLine()
    {
        Assert.Equal("-", SettingsService.StreamIdForLog(null));
        Assert.Equal("-", SettingsService.StreamIdForLog("  "));
        Assert.Equal("dustups-texas", SettingsService.StreamIdForLog(" dustups-texas "));
        var forged = SettingsService.StreamIdForLog("dustups-texas\r\nERROR forged");
        Assert.DoesNotContain("\n", forged, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", forged, StringComparison.Ordinal);
        Assert.Equal("dustups-texas  ERROR forged", forged);
    }

    [Fact]
    public void Load_UnreadableFile_IsMovedAsideBeforeDefaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        const string original = "{ not json";
        File.WriteAllText(path, original);

        try
        {
            var service = new SettingsService(path);
            var loaded = service.Load();

            Assert.True(loaded.Muted);
            Assert.False(service.HadPersistedSettings);
            Assert.True(service.HadUnreadableSettings);
            Assert.False(File.Exists(path));
            Assert.Equal(original, File.ReadAllText(path + ".bad"));

            service.Save(loaded);
            Assert.True(File.Exists(path));
            Assert.Equal(original, File.ReadAllText(path + ".bad"));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Load_ValidFile_StaysInPlace()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, """{"lastUrl":"https://www.youtube.com/watch?v=dQw4w9WgXcQ","muted":false}""");

        try
        {
            var service = new SettingsService(path);
            var loaded = service.Load();

            Assert.False(loaded.Muted);
            Assert.True(service.HadPersistedSettings);
            Assert.False(service.HadUnreadableSettings);
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".bad"));
            Assert.Contains("dQw4w9WgXcQ", loaded.LastUrl, StringComparison.Ordinal);
            Assert.True(loaded.ShowUnavailableNotice);
            Assert.True(loaded.AutoSwitchToFirstAvailable);
            Assert.False(loaded.AllowUnexpectedDonationHosts);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Load_MissingUnavailableNotice_StaysOn_AndExplicitOffRoundTrips()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, """{"muted":false,"paused":false}""");

        try
        {
            var service = new SettingsService(path);
            var loaded = service.Load();
            Assert.True(loaded.ShowUnavailableNotice);

            loaded.ShowUnavailableNotice = false;
            service.Save(loaded);
            var again = new SettingsService(path).Load();
            Assert.False(again.ShowUnavailableNotice);
            Assert.Contains("\"showUnavailableNotice\": false", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.False(again.NoLiveStream);

            again.NoLiveStream = true;
            service.Save(again);
            var blank = new SettingsService(path).Load();
            Assert.True(blank.NoLiveStream);
            Assert.Contains("\"noLiveStream\": true", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.True(blank.AutoSwitchToFirstAvailable);
            Assert.False(blank.AllowUnexpectedDonationHosts);
            blank.AllowUnexpectedDonationHosts = true;
            service.Save(blank);
            var hosts = new SettingsService(path).Load();
            Assert.True(hosts.AllowUnexpectedDonationHosts);
            Assert.Contains("\"allowUnexpectedDonationHosts\": true", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void ClassifyAppVersion_TreatsBlankAsMissing_AndAnyOtherTextAsDifferent()
    {
        Assert.Equal(SettingsService.SettingsAppVersionState.Missing, SettingsService.ClassifyAppVersion(null, AppVersion.Display));
        Assert.Equal(SettingsService.SettingsAppVersionState.Missing, SettingsService.ClassifyAppVersion("  ", AppVersion.Display));
        Assert.Equal(SettingsService.SettingsAppVersionState.Current, SettingsService.ClassifyAppVersion("  " + AppVersion.Display + " ", AppVersion.Display));
        Assert.Equal(SettingsService.SettingsAppVersionState.Different, SettingsService.ClassifyAppVersion("v0.0.0.1", AppVersion.Display));
        Assert.Equal(SettingsService.SettingsAppVersionState.Different, SettingsService.ClassifyAppVersion("v9.9.9.9\nextra", AppVersion.Display));
    }

    [Fact]
    public void Save_WritesTheRunningAppVersion_AndLoadKeepsAnOlderOrDifferentFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, """{"muted":false,"volume":40}""");

        try
        {
            var service = new SettingsService(path);
            var loaded = service.Load();
            Assert.False(loaded.Muted);
            Assert.Equal(40, loaded.Volume);
            Assert.Null(loaded.AppVersion);
            Assert.Equal(SettingsService.SettingsAppVersionState.Missing, service.LoadedAppVersionState);
            Assert.True(service.HadPersistedSettings);
            Assert.False(service.HadUnreadableSettings);

            service.Save(loaded);
            var saved = File.ReadAllText(path);
            Assert.Contains("\"appVersion\": \"" + AppVersion.Display + "\"", saved, StringComparison.Ordinal);
            Assert.Equal(AppVersion.Display, loaded.AppVersion);

            File.WriteAllText(path, """{"muted":true,"volume":15,"appVersion":"v0.0.0.1"}""");
            var other = new SettingsService(path);
            var mismatched = other.Load();
            Assert.True(mismatched.Muted);
            Assert.Equal(15, mismatched.Volume);
            Assert.Equal("v0.0.0.1", other.LoadedAppVersion);
            Assert.Equal(SettingsService.SettingsAppVersionState.Different, other.LoadedAppVersionState);
            Assert.True(File.Exists(path));
            Assert.False(other.HadUnreadableSettings);

            other.Save(mismatched);
            var roundTrip = new SettingsService(path);
            var current = roundTrip.Load();
            Assert.Equal(AppVersion.Display, current.AppVersion);
            Assert.Equal(15, current.Volume);
            Assert.Equal(SettingsService.SettingsAppVersionState.Current, roundTrip.LoadedAppVersionState);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
