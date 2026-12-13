using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class ChatPlacementAndHoldTests
{
    [Fact]
    public void ChatPlacement_RestoresSizeAndPositionOnScreen()
    {
        Assert.True(LiveChatPlacement.TryRestore(
            120,
            80,
            400,
            520,
            0,
            0,
            1920,
            1080,
            out var left,
            out var top,
            out var width,
            out var height));
        Assert.Equal(120, left);
        Assert.Equal(80, top);
        Assert.Equal(400, width);
        Assert.Equal(520, height);
    }

    [Fact]
    public void ChatPlacement_RejectsMissingOrOffScreenBounds()
    {
        Assert.False(LiveChatPlacement.TryRestore(null, 10, 400, 520, 0, 0, 1920, 1080, out _, out _, out _, out _));
        Assert.False(LiveChatPlacement.TryRestore(4000, 80, 400, 520, 0, 0, 1920, 1080, out _, out _, out _, out _));
        Assert.False(LiveChatPlacement.IsUsable(10, 10, 100, 520));
    }

    [Fact]
    public void ChatPlacement_ClampsAWindowThatStillOverlapsTheScreen()
    {
        Assert.True(LiveChatPlacement.TryRestore(
            1800,
            1000,
            400,
            520,
            0,
            0,
            1920,
            1080,
            out var left,
            out var top,
            out var width,
            out var height));
        Assert.Equal(1520, left);
        Assert.Equal(560, top);
        Assert.Equal(400, width);
        Assert.Equal(520, height);
    }

    [Fact]
    public void HeldPicture_KeepsAStillPreviewOnlyWhileTheNextStreamLoads()
    {
        Assert.True(HeldPicture.CanHold(64));
        Assert.False(HeldPicture.CanHold(8));
        var loading = YouTubeUrlHelper.PlayerShellLoadingUrl("Opening the player.", 10, 1);
        Assert.True(HeldPicture.ShouldHoldWhileLoading(loading, alreadyHolding: false));
        Assert.False(HeldPicture.ShouldHoldWhileLoading(loading, alreadyHolding: true));
        Assert.True(HeldPicture.ShouldReleaseForDestination(YouTubeUrlHelper.PlayerShellBlankUrl));
        Assert.False(HeldPicture.ShouldReleaseForDestination(loading));
    }

    [Fact]
    public void ChatVisibility_IsNotPartOfSavedPlacement()
    {
        var names = typeof(ActiveWallpaperAppForLivestreams.Models.AppSettings)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();
        Assert.Contains("LiveChatLeft", names);
        Assert.Contains("LiveChatWidth", names);
        Assert.DoesNotContain("LiveChatVisible", names);
    }
}
