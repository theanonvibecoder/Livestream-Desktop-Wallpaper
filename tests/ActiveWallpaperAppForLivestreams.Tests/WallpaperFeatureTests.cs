using System.Drawing;
using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WallpaperFeatureTests
{
    private static WallpaperScreen Screen(string name, int left, int top, int width, int height, bool primary) =>
        new(name, left, top, width, height, primary);

    private static IReadOnlyList<WallpaperScreen> TwoScreens() => new[]
    {
        Screen(@"\\.\DISPLAY1", 0, 0, 1920, 1080, primary: true),
        Screen(@"\\.\DISPLAY2", 1920, 0, 1920, 1080, primary: false)
    };

    [Fact]
    public void Screens_DefaultToThePrimary_AndAllScreensSpansBoth()
    {
        var connected = TwoScreens();
        var primary = WallpaperScreens.Resolve(connected, WallpaperChoice.PrimaryOnly);
        var only = Assert.Single(primary);
        Assert.True(only.Primary);

        var all = WallpaperScreens.Resolve(connected, new WallpaperChoice(true, Array.Empty<string>()));
        Assert.Equal(2, all.Count);
        var span = WallpaperScreens.Union(all);
        Assert.Equal(0, span.Left);
        Assert.Equal(0, span.Top);
        Assert.Equal(3840, span.Width);
        Assert.Equal(1080, span.Height);
    }

    [Fact]
    public void Screens_SkipAMissingDevice_AndClipTheGapBetweenChosenScreens()
    {
        var connected = new[]
        {
            Screen(@"\\.\DISPLAY1", 0, 0, 100, 100, primary: true),
            Screen(@"\\.\DISPLAY2", 300, 0, 100, 100, primary: false)
        };

        var missing = WallpaperScreens.Resolve(
            connected,
            WallpaperScreens.FromSettings(allScreens: false, new[] { @"\\.\DISPLAY9" }));
        Assert.Equal(@"\\.\DISPLAY1", Assert.Single(missing).DeviceName);

        var both = WallpaperScreens.Resolve(
            connected,
            WallpaperScreens.FromSettings(allScreens: false, new[] { @"\\.\DISPLAY2", @"\\.\DISPLAY1" }));
        var rects = WallpaperScreens.RegionRects(both);
        Assert.Equal(2, rects.Count);
        Assert.Contains(rects, rect => rect.X == 0 && rect.Width == 100);
        Assert.Contains(rects, rect => rect.X == 300 && rect.Width == 100);
        Assert.DoesNotContain(rects, rect => rect.X == 100);
    }

    [Fact]
    public void Screens_RegionStaysInsideTheWindowWhenAMonitorIsLeftOfThePrimary()
    {
        var connected = new[]
        {
            Screen(@"\\.\DISPLAY1", 0, 0, 100, 100, primary: true),
            Screen(@"\\.\DISPLAY2", -200, 10, 80, 60, primary: false)
        };

        var rects = WallpaperScreens.RegionRects(connected);
        Assert.All(rects, rect =>
        {
            Assert.True(rect.X >= 0);
            Assert.True(rect.Y >= 0);
        });
        Assert.Contains(rects, rect => rect.X == 0 && rect.Y == 10 && rect.Width == 80 && rect.Height == 60);
        Assert.Contains(rects, rect => rect.X == 200 && rect.Y == 0 && rect.Width == 100 && rect.Height == 100);
    }

    [Fact]
    public void Screens_ToggleKeepsOneScreen_AndTreatsEveryScreenAsAll()
    {
        var connected = TwoScreens();
        var all = WallpaperScreens.Toggle(connected, WallpaperChoice.PrimaryOnly, deviceName: null, toggleAll: true);
        Assert.True(all.AllScreens);

        var back = WallpaperScreens.Toggle(connected, all, deviceName: null, toggleAll: true);
        Assert.False(back.AllScreens);
        Assert.Empty(back.DeviceNames);

        var added = WallpaperScreens.Toggle(
            connected,
            WallpaperChoice.PrimaryOnly,
            @"\\.\DISPLAY2",
            toggleAll: false);
        Assert.True(added.AllScreens);

        var oneLeft = WallpaperScreens.Toggle(
            connected,
            new WallpaperChoice(false, new[] { @"\\.\DISPLAY2" }),
            @"\\.\DISPLAY2",
            toggleAll: false);
        Assert.Equal(@"\\.\DISPLAY2", Assert.Single(oneLeft.DeviceNames));
    }

    [Fact]
    public void Pins_StayAboveLiveNow_AndCapAtEight()
    {
        var category = new StreamCategory
        {
            Name = "Habitat",
            FamilyFriendly = true,
            Streams =
            {
                Stream("a", "A"),
                Stream("b", "B"),
                Stream("c", "C")
            }
        };
        var categories = new[] { category };
        var pinned = CatalogMenuLayout.TogglePin(null, "b", categories);
        pinned = CatalogMenuLayout.TogglePin(pinned, "a", categories);
        Assert.Equal(new[] { "a", "b" }, pinned);

        var folders = CatalogMenuLayout.Build(categories, selectedStreamId: null, availability: null, pinnedStreamIds: pinned);
        Assert.Equal(CatalogMenuLayout.PinnedFolderName, folders[0].Name);
        Assert.Equal(CatalogMenuLayout.LiveNowFolderName, folders[1].Name);
        Assert.Equal("a", folders[0].Rows[0].Stream?.Id);
        Assert.StartsWith(CatalogMenuLayout.PinMark, folders[0].Rows[0].Label);
        Assert.Contains("Right-click to unpin", folders[0].Rows[0].ToolTip, StringComparison.Ordinal);

        var many = Enumerable.Range(0, 10).Select(index => "s" + index).ToList();
        var wide = new StreamCategory
        {
            Name = "Wide",
            FamilyFriendly = true,
            Streams = many.Select(id => Stream(id, id)).ToList()
        };
        var capped = CatalogMenuLayout.NormalizePins(many, new[] { wide });
        Assert.Equal(CatalogMenuLayout.MaxPinnedStreams, capped.Count);
        Assert.Equal("s0", capped[0]);

        var removed = CatalogMenuLayout.TogglePin(pinned, "a", categories);
        Assert.Equal("b", Assert.Single(removed));
        Assert.Equal(pinned, CatalogMenuLayout.TogglePin(pinned, "recorded:nope", categories));
        Assert.Empty(CatalogMenuLayout.NormalizePins(new[] { "missing" }, categories));
    }

    [Fact]
    public void DonationLink_RejectsAnythingButHttps_AndHidesWhenNothingIsPlaying()
    {
        Assert.True(DonationLinks.TryNormalize(" https://wolf.org/support/ ", out var url));
        Assert.Equal("https://wolf.org/support/", url);
        Assert.True(DonationLinks.TryNormalize("https://wolf.org:443/support/", out _));
        Assert.False(DonationLinks.TryNormalize("http://wolf.org/support/", out _));
        Assert.False(DonationLinks.TryNormalize("https://user:secret@wolf.org/support/", out _));
        Assert.False(DonationLinks.TryNormalize("https://wolf.org:8443/support/", out _));
        Assert.False(DonationLinks.TryNormalize("https://localhost/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://127.0.0.1/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://[::1]/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://2130706433/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://0/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://0.0.0.0/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://10.1.2.3/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://192.168.0.1/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://172.16.0.1/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://169.254.169.254/latest/", out _));
        Assert.False(DonationLinks.TryNormalize("https://[fc00::1]/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://[fe80::1]/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://[::ffff:10.0.0.1]/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://example.com%5C@evil.com/donate", out _));
        Assert.False(DonationLinks.TryNormalize("https://wolf.org/foo\\bar", out _));
        Assert.False(DonationLinks.TryNormalize("https://wolf.org/a b", out var spaced));
        Assert.Equal(string.Empty, spaced);
        Assert.False(DonationLinks.TryNormalize("/donate", out _));

        var stream = Stream("wolf", "International Wolf Center");
        stream.DonationUrl = "https://wolf.org/support/";
        Assert.Equal("Donate to International Wolf Center", DonationLinks.MenuText(stream, noLiveStream: false));
        Assert.Null(DonationLinks.MenuText(stream, noLiveStream: true));
        stream.DonationUrl = null;
        Assert.Null(DonationLinks.MenuText(stream, noLiveStream: false));
        Assert.Null(DonationLinks.MenuText(null, noLiveStream: false));

        stream.AboutUrl = "https://wolf.org/about/";
        Assert.Equal("About International Wolf Center", DonationLinks.ProjectAboutMenuText(true, stream, false));
        Assert.Null(DonationLinks.ProjectAboutMenuText(false, stream, false));
        Assert.Null(DonationLinks.DonateMenuText(false, stream, false));
        Assert.Null(DonationLinks.ProjectAboutMenuText(true, stream, true));
        stream.DonationUrl = "https://wolf.org/support/";
        Assert.Null(DonationLinks.ProjectAboutMenuText(true, stream, false));
        stream.DonationUrl = null;
        stream.AboutUrl = "http://wolf.org/about";
        Assert.Null(DonationLinks.ProjectAboutMenuText(true, stream, false));
        stream.Id = "recording:abc";
        stream.AboutUrl = "https://wolf.org/about/";
        Assert.Null(DonationLinks.ProjectAboutMenuText(true, stream, false));
        Assert.True(PackageFeatures.DonationsEnabled);
    }

    [Fact]
    public void EmbeddedCatalog_KeepsOnlyVerifiedHttpsDonationPages()
    {
        var streams = new StreamCatalogService().FamilyFriendlyCategories
            .SelectMany(category => category.Streams)
            .ToList();
        var withDonation = streams.Where(stream => stream.DonationUrl is not null).ToList();
        Assert.Equal(34, withDonation.Count);
        Assert.All(withDonation, stream =>
        {
            Assert.True(DonationLinks.TryNormalize(stream.DonationUrl, out var url));
            Assert.Equal(stream.DonationUrl, url);
        });
        Assert.Equal(
            "https://www.birds.cornell.edu/home/give/",
            streams.Single(stream => stream.Id == "cornell-lab-bird-cams").DonationUrl);
        Assert.Null(streams.Single(stream => stream.Id == "explore-org").DonationUrl);
        Assert.Equal(
            "https://teamdustups.com/contribute",
            streams.Single(stream => stream.Id == "dustups-texas").DonationUrl);
        Assert.Equal(
            "https://wwf.panda.org/support_wwf/",
            streams.Single(stream => stream.Id == "wwf-international").DonationUrl);
        Assert.Equal(
            "https://glacier.org/donate-en/",
            streams.Single(stream => stream.Id == "glacier-nps").DonationUrl);
        Assert.Equal(
            "https://birdlife.org.au/donate/",
            streams.Single(stream => stream.Id == "sea-eagle-cam").DonationUrl);
        Assert.Null(streams.Single(stream => stream.Id == "us-fish-and-wildlife").DonationUrl);
        Assert.Null(streams.Single(stream => stream.Id == "yellowstone-nps").DonationUrl);
        Assert.Null(streams.Single(stream => stream.Id == "explore-great-apes").DonationUrl);
        Assert.Equal(
            "https://explore.org/about-us",
            streams.Single(stream => stream.Id == "explore-org").AboutUrl);
        Assert.Equal(
            "https://www.fws.gov/about-us",
            streams.Single(stream => stream.Id == "us-fish-and-wildlife").AboutUrl);
        Assert.Equal(
            "https://www.nps.gov/yell/index.htm",
            streams.Single(stream => stream.Id == "yellowstone-nps").AboutUrl);
        Assert.Null(streams.Single(stream => stream.Id == "san-diego-zoo").AboutUrl);
        Assert.Null(streams.Single(stream => stream.Id == "australian-wildlife-cam-queensland").AboutUrl);
        Assert.Null(streams.Single(stream => stream.Id == "dustups-texas").AboutUrl);
        Assert.Equal(19, streams.Count(stream => stream.AboutUrl is not null));
        Assert.All(streams.Where(stream => stream.AboutUrl is not null), stream =>
        {
            Assert.Null(stream.DonationUrl);
            Assert.True(DonationLinks.TryNormalize(stream.AboutUrl, out _));
        });
    }

    [Fact]
    public void Sanitize_DropsADonationLinkThatIsNotHttps()
    {
        var raw = new StreamCatalogDocument
        {
            DefaultStreamId = "a",
            Categories =
            {
                new StreamCategory
                {
                    Id = "habitat",
                    Name = "Habitat",
                    FamilyFriendly = true,
                    Streams =
                    {
                        new CatalogStream
                        {
                            Id = "a",
                            Name = "A",
                            Url = "https://www.youtube.com/@dustupstexas/live",
                            ChannelId = "UCuH95ifiMkXSCEj5TEdc_Cw",
                            DonationUrl = "http://example.com/donate",
                            AboutUrl = "http://example.com/about"
                        }
                    }
                }
            }
        };

        var sanitized = StreamCatalogService.Sanitize(raw);
        Assert.Null(sanitized.Categories[0].Streams[0].DonationUrl);
        Assert.Null(sanitized.Categories[0].Streams[0].AboutUrl);
    }

    [Fact]
    public void Settings_RoundTripVolumePinsAndScreens()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        try
        {
            var service = new SettingsService(path);
            service.Save(new AppSettings
            {
                Muted = true,
                Volume = 40,
                WallpaperAllScreens = false,
                WallpaperScreenDeviceNames = new List<string> { @"\\.\DISPLAY2" },
                PinnedStreamIds = new List<string> { "cornell-lab-bird-cams" }
            });

            var loaded = new SettingsService(path).Load();
            Assert.Equal(40, loaded.Volume);
            Assert.False(loaded.WallpaperAllScreens);
            Assert.Equal(@"\\.\DISPLAY2", Assert.Single(loaded.WallpaperScreenDeviceNames));
            Assert.Equal("cornell-lab-bird-cams", Assert.Single(loaded.PinnedStreamIds));

            File.WriteAllText(path, """{"muted":true,"volume":400}""");
            var clamped = new SettingsService(path).Load();
            Assert.Equal(100, clamped.Volume);
            Assert.NotNull(clamped.PinnedStreamIds);
            Assert.NotNull(clamped.WallpaperScreenDeviceNames);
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
    public void CoalescedApply_KeepsOneRunnerAndAppliesTheNewestRequest()
    {
        var gate = new CoalescedApply();
        Assert.True(gate.TryBegin(1));
        Assert.False(gate.TryBegin(2));
        Assert.False(gate.TryBegin(4));
        Assert.True(gate.ContinueAfter(1));
        Assert.False(gate.ContinueAfter(4));
        Assert.True(gate.TryBegin(5));
        Assert.False(gate.ContinueAfter(5));
    }

    [Fact]
    public void CoalescedApply_AbandonRestartsOnlyWhileARequestIsWaiting()
    {
        var gate = new CoalescedApply();
        Assert.True(gate.TryBegin(1));
        Assert.True(gate.AbandonAndRestartIfPending());
        Assert.False(gate.TryBegin(2));
        Assert.False(gate.ContinueAfter(2));
        Assert.False(gate.AbandonAndRestartIfPending());

        Assert.True(gate.TryBegin(3));
        gate.ForceIdle();
        Assert.True(gate.TryBegin(4));
        Assert.False(gate.ContinueAfter(4));
    }

    [Fact]
    public void DonateEmphasis_UsesAReadableColorOnLightDarkAndHighContrast()
    {
        var onWhite = DonateMenuEmphasis.TextColor(Color.White, highContrast: false, highContrastColor: Color.Red);
        Assert.Equal(DonateMenuEmphasis.OnLightBackground, onWhite);
        Assert.True(DonateMenuEmphasis.Contrast(onWhite, Color.White) >= DonateMenuEmphasis.MinimumContrast);

        var onNearBlack = DonateMenuEmphasis.TextColor(Color.FromArgb(32, 32, 32), highContrast: false, highContrastColor: Color.Red);
        Assert.Equal(DonateMenuEmphasis.OnDarkBackground, onNearBlack);
        Assert.True(DonateMenuEmphasis.Contrast(onNearBlack, Color.FromArgb(32, 32, 32)) >= DonateMenuEmphasis.MinimumContrast);

        var onGray = DonateMenuEmphasis.TextColor(Color.FromArgb(128, 128, 128), highContrast: false, highContrastColor: Color.Red);
        Assert.True(DonateMenuEmphasis.Contrast(onGray, Color.FromArgb(128, 128, 128)) >= DonateMenuEmphasis.MinimumContrast);

        var highContrastColor = Color.FromArgb(255, 255, 0);
        Assert.Equal(
            highContrastColor,
            DonateMenuEmphasis.TextColor(Color.Black, highContrast: true, highContrastColor));
    }

    [Fact]
    public void PinClick_RightClickDoesNotPlay_AndTheNextLeftClickDoes()
    {
        var gate = new PinClickGate();
        Assert.True(gate.OnMouseDown(rightButton: true));
        Assert.False(gate.ShouldPlay());

        Assert.True(gate.OnMouseDown(rightButton: true));
        Assert.False(gate.OnMouseDown(rightButton: false));
        Assert.True(gate.ShouldPlay());
        Assert.True(gate.ShouldPlay());
    }

    private static CatalogStream Stream(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ"
    };
}
