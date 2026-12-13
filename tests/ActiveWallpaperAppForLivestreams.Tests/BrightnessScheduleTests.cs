using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class BrightnessScheduleTests
{
    [Fact]
    public void Schedule_StaysOffAndLeavesDayBrightnessUnchanged()
    {
        var noonUtc = new DateTimeOffset(2026, 6, 15, 18, 0, 0, TimeSpan.Zero);
        Assert.Equal(80, BrightnessSchedule.EffectiveBrightness(false, 80, "America/Chicago", noonUtc));
        Assert.False(new ActiveWallpaperAppForLivestreams.Models.AppSettings().DimAtSiteNight);
    }

    [Fact]
    public void Schedule_DimsOnlyOutsideTheSiteDaytimeWindow()
    {
        // 18:00 UTC is 13:00 in Chicago during daylight time, inside 7:00-19:00.
        var day = new DateTimeOffset(2026, 6, 15, 18, 0, 0, TimeSpan.Zero);
        Assert.Equal(100, BrightnessSchedule.EffectiveBrightness(true, 100, "America/Chicago", day));

        // 06:00 UTC is 01:00 in Chicago, outside the daytime window.
        var night = new DateTimeOffset(2026, 6, 15, 6, 0, 0, TimeSpan.Zero);
        Assert.True(BrightnessSchedule.IsSiteNight("America/Chicago", night));
        Assert.Equal(60, BrightnessSchedule.EffectiveBrightness(true, 100, "America/Chicago", night));
        Assert.Equal(100, BrightnessSchedule.EffectiveBrightness(true, 100, null, night));
    }

    [Fact]
    public void PortableNote_NamesRuntimesAndSettingsFolder()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "packaging", "FIRST-RUN.txt"));
        Assert.Contains(".NET 8 Desktop Runtime", text, StringComparison.Ordinal);
        Assert.Contains("WebView2", text, StringComparison.Ordinal);
        Assert.Contains("%AppData%\\ActiveWallpaperAppForLivestreams", text, StringComparison.Ordinal);
        Assert.Contains("Show live chat", text, StringComparison.Ordinal);
    }
}
