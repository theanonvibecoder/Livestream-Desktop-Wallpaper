using System.Drawing;
using System.Windows.Forms;
using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class TrayMenuTextTests
{
    [Theory]
    [InlineData("Wildlife & Habitat Restoration", "Wildlife && Habitat Restoration")]
    [InlineData("Dustups Ranch (Sierra Blanca, TX, USA)", "Dustups Ranch (Sierra Blanca, TX, USA)")]
    [InlineData("A & B & C", "A && B && C")]
    public void EscapeMenuText_DoublesAmpersands(string input, string expected)
    {
        Assert.Equal(expected, TrayIconService.EscapeMenuText(input));
    }

    [Fact]
    public void Tooltip_UsesTheProductNameAndFitsTheTrayLimit()
    {
        var muted = TrayIconService.FormatTooltip(noLiveStream: true, "No livestream", paused: false, muted: true);
        var sound = TrayIconService.FormatTooltip(noLiveStream: true, "No livestream", paused: false, muted: false);
        Assert.StartsWith(AppVersion.ProductName + " " + AppVersion.Display, muted, StringComparison.Ordinal);
        Assert.Contains("no livestream, muted", muted, StringComparison.Ordinal);
        Assert.Contains("no livestream, sound on", sound, StringComparison.Ordinal);
        Assert.True(muted.Length <= TrayIconService.TrayTipLimit);
        Assert.True(sound.Length <= TrayIconService.TrayTipLimit);

        var dustups = TrayIconService.FormatTooltip(false, "Dustups Ranch (Sierra Blanca, TX, USA)", paused: false, muted: false);
        Assert.Contains("playing, sound on", dustups, StringComparison.Ordinal);
        Assert.EndsWith("Dustups Ranch (Sierra Blanca, TX, USA)", dustups, StringComparison.Ordinal);
        Assert.True(dustups.Length <= TrayIconService.TrayTipLimit);

        var playing = TrayIconService.FormatTooltip(false, new string('A', 200), paused: false, muted: false);
        Assert.Equal(TrayIconService.TrayTipLimit, playing.Length);
        Assert.Contains("playing, sound on", playing, StringComparison.Ordinal);
        Assert.StartsWith(AppVersion.ProductName, playing, StringComparison.Ordinal);

        using var icon = new NotifyIcon();
        icon.Text = dustups;
        Assert.Equal(dustups, icon.Text);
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

    [Fact]
    public void RecordingTransport_IsTheBottomRowOnlyWhileARecordingIsPlaying()
    {
        using var tray = new TrayIconService();
        var captions = tray.MainMenuCaptions();
        var transport = RecordingTransport.WindowTitle + "…";
        Assert.Equal("Family Friendly streams", captions[^1]);
        Assert.DoesNotContain(transport, captions);
        Assert.True(tray.RecordingTransportIsBottomGroup());
        var quit = -1;
        var about = -1;
        for (var i = 0; i < captions.Count; i++)
        {
            if (captions[i] == "Quit " + AppVersion.ProductName)
            {
                quit = i;
            }
            else if (captions[i] == "About…")
            {
                about = i;
            }
        }

        Assert.True(quit >= 0 && about > quit && about < captions.Count - 1);
        Assert.Contains("Quiet hours…", captions);
        Assert.Contains("Check for updates…", captions);
        Assert.Contains("Brightness 100%", captions);
        Assert.DoesNotContain("Live now", captions);
        var updates = -1;
        for (var i = 0; i < captions.Count; i++)
        {
            if (captions[i] == "Check for updates…")
            {
                updates = i;
            }
        }

        Assert.True(updates > quit && updates < about);

        tray.UpdateRecordingTransport(true);
        var shown = tray.MainMenuCaptions();
        Assert.Equal(transport, shown[^1]);
        Assert.Equal("Family Friendly streams", shown[^2]);
        Assert.True(tray.RecordingTransportIsBottomGroup());

        tray.UpdateRecordingTransport(false);
        Assert.Equal("Family Friendly streams", tray.MainMenuCaptions()[^1]);
        Assert.True(tray.RecordingTransportIsBottomGroup());
    }

    [Fact]
    public void RecordingTransport_UsesAReadableColorDistinctFromDonate()
    {
        var light = Color.White;
        var dark = Color.FromArgb(32, 32, 32);
        var transportLight = DonateMenuEmphasis.TransportTextColor(light, highContrast: false, Color.Blue);
        var transportDark = DonateMenuEmphasis.TransportTextColor(dark, highContrast: false, Color.Blue);
        Assert.NotEqual(DonateMenuEmphasis.TextColor(light, false, Color.Blue), transportLight);
        Assert.NotEqual(DonateMenuEmphasis.TextColor(dark, false, Color.Blue), transportDark);
        Assert.True(DonateMenuEmphasis.Contrast(transportLight, light) >= DonateMenuEmphasis.MinimumContrast);
        Assert.True(DonateMenuEmphasis.Contrast(transportDark, dark) >= DonateMenuEmphasis.MinimumContrast);
        Assert.Equal(Color.Blue, DonateMenuEmphasis.TransportTextColor(light, highContrast: true, Color.Blue));
    }

    [Fact]
    public void LiveChatMenu_UsesAReadableColorDistinctFromDonateAndTransport()
    {
        var light = Color.White;
        var dark = Color.FromArgb(32, 32, 32);
        var chatLight = DonateMenuEmphasis.LiveChatTextColor(light, highContrast: false, Color.Blue);
        var chatDark = DonateMenuEmphasis.LiveChatTextColor(dark, highContrast: false, Color.Blue);
        Assert.Equal(DonateMenuEmphasis.LiveChatOnLight, chatLight);
        Assert.Equal(DonateMenuEmphasis.LiveChatOnDark, chatDark);
        Assert.NotEqual(DonateMenuEmphasis.TextColor(light, false, Color.Blue), chatLight);
        Assert.NotEqual(DonateMenuEmphasis.TransportTextColor(light, false, Color.Blue), chatLight);
        Assert.NotEqual(DonateMenuEmphasis.TextColor(dark, false, Color.Blue), chatDark);
        Assert.NotEqual(DonateMenuEmphasis.TransportTextColor(dark, false, Color.Blue), chatDark);
        Assert.True(DonateMenuEmphasis.Contrast(chatLight, light) >= DonateMenuEmphasis.MinimumContrast);
        Assert.True(DonateMenuEmphasis.Contrast(chatDark, dark) >= DonateMenuEmphasis.MinimumContrast);
        Assert.Equal(Color.Blue, DonateMenuEmphasis.LiveChatTextColor(light, highContrast: true, Color.Blue));
    }

    [Fact]
    public void Tooltip_NamesSleepGameAndQuietHoursWithoutChangingThePauseWord()
    {
        var sleep = TrayIconService.FormatTooltip(
            false, "Wolf", paused: false, muted: true, hold: PlaybackHold.Kind.Sleep);
        var game = TrayIconService.FormatTooltip(
            false, "Wolf", paused: true, muted: false, hold: PlaybackHold.Kind.Game);
        var quiet = TrayIconService.FormatTooltip(
            false, "Wolf", paused: false, muted: false, volume: 40, hold: PlaybackHold.Kind.QuietHours);
        Assert.Contains("paused for sleep", sleep, StringComparison.Ordinal);
        Assert.DoesNotContain("playing", sleep, StringComparison.Ordinal);
        Assert.Contains("paused for a game", game, StringComparison.Ordinal);
        Assert.Contains("paused for quiet hours", quiet, StringComparison.Ordinal);
        Assert.Contains("sound 40%", quiet, StringComparison.Ordinal);
        Assert.Equal(
            "Paused for sleep: Wolf",
            PlaybackHold.StatusLine(PlaybackHold.Kind.Sleep, userPaused: true, "Wolf"));
        Assert.Equal("Playing: Wolf", PlaybackHold.StatusLine(PlaybackHold.Kind.None, userPaused: false, "Wolf"));
        Assert.Equal("Paused: Wolf", PlaybackHold.StatusLine(PlaybackHold.Kind.None, userPaused: true, "Wolf"));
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

    [Theory]
    [InlineData(true, "On. Startup plays the first livestream a check has marked live.")]
    [InlineData(false, "Off. Startup keeps the saved livestream.")]
    public void AutoFirstAvailableItem_IsOneCheckedToggle(bool enabled, string tip)
    {
        using var item = new ToolStripMenuItem("placeholder") { Checked = !enabled, CheckOnClick = true };
        TrayIconService.ApplyAutoFirstAvailableMenu(item, enabled);
        Assert.False(item.CheckOnClick);
        Assert.Equal(enabled, item.Checked);
        Assert.Equal("Auto-switch to first livestream", item.Text);
        Assert.Equal(tip, item.ToolTipText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClearWebViewDataItem_IsArmedUntilTheNextStart(bool armed)
    {
        using var item = new ToolStripMenuItem("placeholder") { Checked = !armed, CheckOnClick = true };
        TrayIconService.ApplyClearWebViewDataMenu(item, armed);
        Assert.False(item.CheckOnClick);
        Assert.Equal(armed, item.Checked);
        Assert.Equal(WebViewProfile.ClearOnNextStartCaption, item.Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecordingTransportItem_IsOnlyAvailableForARecording(bool available)
    {
        using var item = new ToolStripMenuItem(RecordingTransport.WindowTitle + "…")
        {
            Visible = !available,
            Enabled = !available
        };
        TrayIconService.ApplyRecordingTransportMenu(item, available);
        Assert.Equal(available, item.Available);
        Assert.Equal(available, item.Enabled);
        Assert.Equal(RecordingTransport.WindowTitle + "…", item.Text);
    }

    [Fact]
    public void TrayItems_DescribeThemselvesFromTheirTooltips()
    {
        using var tray = new TrayIconService();
        Assert.Contains("Best-effort", tray.PauseAccessibleDescription, StringComparison.Ordinal);
        Assert.Contains("ignore pause", tray.PauseAccessibleDescription, StringComparison.Ordinal);
        tray.UpdatePauseState(true);
        Assert.Contains("Best-effort", tray.PauseAccessibleDescription, StringComparison.Ordinal);
    }

    [Fact]
    public void TraySliders_NameTheCurrentPercent()
    {
        using var tray = new TrayIconService();
        Assert.Equal("Volume 100%", tray.VolumeAccessibleName);
        Assert.Equal("Brightness 100%", tray.BrightnessAccessibleName);
        tray.UpdateVolume(40);
        tray.UpdateBrightness(25);
        Assert.Equal("Volume 40%", tray.VolumeAccessibleName);
        Assert.Equal("Brightness 25%", tray.BrightnessAccessibleName);
        tray.UpdateAppliedBrightness(25, 15);
        Assert.Equal("Brightness 15% (night, chosen 25%)", tray.BrightnessAccessibleName);
        Assert.Equal("Volume 40%", tray.VolumeAccessibleName);
    }

    [Fact]
    public void TrayStatus_NamesTheCurrentStatusAndStaysDisabled()
    {
        using var tray = new TrayIconService();
        Assert.False(tray.StatusItemEnabled);
        Assert.Equal(tray.StatusText, tray.StatusAccessibleName);
        tray.UpdateStatus("Wolf", muted: true, paused: false);
        Assert.False(tray.StatusItemEnabled);
        Assert.Equal("Playing: Wolf", tray.StatusText);
        Assert.Equal(tray.StatusText, tray.StatusAccessibleName);
        tray.UpdateStatus("Wolf", muted: true, paused: true);
        Assert.Equal("Paused: Wolf", tray.StatusText);
        Assert.Equal(tray.StatusText, tray.StatusAccessibleName);
        Assert.False(tray.StatusItemEnabled);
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
