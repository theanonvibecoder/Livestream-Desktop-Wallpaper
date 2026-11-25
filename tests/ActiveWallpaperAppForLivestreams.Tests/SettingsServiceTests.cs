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
