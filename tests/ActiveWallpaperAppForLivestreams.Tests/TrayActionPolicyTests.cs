using ActiveWallpaperAppForLivestreams;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class TrayActionPolicyTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    public void ShouldAcceptTrayAction_LetsQuitThroughAnOpenDialog(bool dialogOpen, bool isQuit, bool expected)
    {
        Assert.Equal(expected, App.ShouldAcceptTrayAction(dialogOpen, isQuit));
    }
}
