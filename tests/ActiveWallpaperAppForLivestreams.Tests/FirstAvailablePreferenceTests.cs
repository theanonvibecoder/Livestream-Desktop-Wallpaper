using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class FirstAvailablePreferenceTests
{
    [Theory]
    [InlineData("--no-first-available", true)]
    [InlineData("/no-first-available", true)]
    [InlineData("  --NO-FIRST-AVAILABLE  ", true)]
    [InlineData("--no-first-available-now", false)]
    [InlineData("--signal-quit", false)]
    public void DisableRequest_MatchesOnlyTheInstallSwitch(string arg, bool expected)
    {
        Assert.Equal(expected, FirstAvailablePreference.IsDisableRequest(new[] { arg }));
    }

    [Fact]
    public void DisableRequest_IsFalseWhenArgumentsAreMissing()
    {
        Assert.False(FirstAvailablePreference.IsDisableRequest(null));
    }

    [Fact]
    public void Marker_TurnsTheFirstLaunchOff_AndLeavesASavedChoiceAlone()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-first-" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(dir, "settings.json");
        var marker = Path.Combine(dir, FirstAvailablePreference.MarkerFileName);
        Directory.CreateDirectory(dir);

        try
        {
            Assert.True(FirstAvailablePreference.WriteDisableMarker(dir));
            Assert.True(File.Exists(marker));
            Assert.Equal(string.Empty, File.ReadAllText(marker));

            var first = new SettingsService(settingsPath);
            var loaded = first.Load();
            Assert.False(first.HadPersistedSettings);
            Assert.True(loaded.AutoSwitchToFirstAvailable);
            Assert.True(first.ConsumeNoFirstAvailableMarker());
            Assert.False(File.Exists(marker));

            loaded.AutoSwitchToFirstAvailable = false;
            first.Save(loaded);

            Assert.False(FirstAvailablePreference.WriteDisableMarker(dir));
            Assert.False(File.Exists(marker));
            var saved = new SettingsService(settingsPath).Load();
            Assert.False(saved.AutoSwitchToFirstAvailable);
            Assert.Contains("\"autoSwitchToFirstAvailable\": false", File.ReadAllText(settingsPath), StringComparison.Ordinal);

            File.WriteAllText(marker, "leftover");
            var again = new SettingsService(settingsPath);
            again.Load();
            Assert.False(again.ConsumeNoFirstAvailableMarker());
            Assert.False(File.Exists(marker));
            Assert.False(new SettingsService(settingsPath).Load().AutoSwitchToFirstAvailable);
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
    public void MissingAutoSwitchKey_StaysOn()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-first-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, """{"muted":true}""");

        try
        {
            var loaded = new SettingsService(path).Load();
            Assert.True(loaded.AutoSwitchToFirstAvailable);
            Assert.False(new SettingsService(path).ConsumeNoFirstAvailableMarker());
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
