using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class TrayMenuTextTests
{
    [Theory]
    [InlineData("Wildlife & Habitat Restoration", "Wildlife && Habitat Restoration")]
    [InlineData("Dust Ups Texas", "Dust Ups Texas")]
    [InlineData("A & B & C", "A && B && C")]
    public void EscapeMenuText_DoublesAmpersands(string input, string expected)
    {
        Assert.Equal(expected, TrayIconService.EscapeMenuText(input));
    }
}
