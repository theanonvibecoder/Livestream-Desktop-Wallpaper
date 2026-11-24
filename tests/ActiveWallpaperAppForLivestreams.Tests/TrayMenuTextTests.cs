using System.Windows.Forms;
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

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void CatalogRebuild_WaitsUntilTheTrayMenuCloses(bool menuOpen, bool applyNow)
    {
        Assert.Equal(applyNow, TrayIconService.ShouldApplyCatalogRebuild(menuOpen));
    }

    [Fact]
    public void CatalogRebuild_DoesNotRunOnTheMenuClosedStack()
    {
        Assert.False(TrayIconService.RebuildCatalogOnMenuClosedStack());
    }

    [Theory]
    [InlineData(true, "Unmute audio")]
    [InlineData(false, "Mute audio")]
    public void MuteItem_HasNoCheckMark(bool muted, string caption)
    {
        using var item = new ToolStripMenuItem("placeholder") { Checked = true };
        TrayIconService.ApplyMuteMenu(item, muted);
        Assert.False(item.Checked);
        Assert.Equal(caption, item.Text);
    }

    [Theory]
    [InlineData(true, "Hide unavailable message")]
    [InlineData(false, "Show unavailable message")]
    public void UnavailableNoticeItem_HasNoCheckMark(bool show, string caption)
    {
        using var item = new ToolStripMenuItem("placeholder") { Checked = true };
        TrayIconService.ApplyUnavailableNoticeMenu(item, show);
        Assert.False(item.Checked);
        Assert.Equal(caption, item.Text);
    }

    [Fact]
    public void LeftClick_OpensTheSameMenuAsRightClick()
    {
        Assert.True(TrayIconService.NotifyIconShowsContextMenu);
        Assert.True(TrayIconService.ShouldOpenMenuOnMouseUp(MouseButtons.Left));
        Assert.False(TrayIconService.ShouldOpenMenuOnMouseUp(MouseButtons.Right));
        Assert.False(TrayIconService.ShouldOpenMenuOnMouseUp(MouseButtons.Middle));
    }
}
