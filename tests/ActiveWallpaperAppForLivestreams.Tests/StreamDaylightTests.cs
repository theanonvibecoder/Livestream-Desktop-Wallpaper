using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class StreamDaylightTests
{
    private static readonly DateTimeOffset WinterUtc = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset SummerUtc = new(2026, 7, 15, 18, 0, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo Pacific = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

    [Fact]
    public void TryDescribe_SkipsABlankOrUnknownZone()
    {
        Assert.Null(StreamDaylight.TryDescribe(null, WinterUtc, Pacific));
        Assert.Null(StreamDaylight.TryDescribe("  ", WinterUtc, Pacific));
        Assert.Null(StreamDaylight.TryDescribe("Not/AZone", WinterUtc, Pacific));
        Assert.Null(StreamDaylight.NormalizeZone("Not/AZone"));
        Assert.Equal("America/Chicago", StreamDaylight.NormalizeZone("  America/Chicago  "));
    }

    [Fact]
    public void TryDescribe_ConvertsWinterAndSummerDaytimeIntoTheUsersZone()
    {
        Assert.Equal(
            "Central Time (US & Canada), UTC-6. Daytime there is about 5:00 AM–5:00 PM your time.",
            StreamDaylight.TryDescribe("America/Chicago", WinterUtc, Pacific));
        Assert.Equal(
            "Central Time (US & Canada), UTC-5. Daytime there is about 5:00 AM–5:00 PM your time.",
            StreamDaylight.TryDescribe("America/Chicago", SummerUtc, Pacific));
        Assert.Equal(
            "Brisbane, UTC+10. Daytime there is about 1:00 PM–1:00 AM your time.",
            StreamDaylight.TryDescribe("Australia/Brisbane", WinterUtc, Pacific));

        var melbourneWinter = StreamDaylight.TryDescribe("Australia/Melbourne", WinterUtc, Pacific);
        var melbourneSummer = StreamDaylight.TryDescribe("Australia/Melbourne", SummerUtc, Pacific);
        Assert.Contains("UTC+11", melbourneWinter, StringComparison.Ordinal);
        Assert.Contains("12:00 PM–12:00 AM", melbourneWinter, StringComparison.Ordinal);
        Assert.Contains("UTC+10", melbourneSummer, StringComparison.Ordinal);
        Assert.Contains("2:00 PM–2:00 AM", melbourneSummer, StringComparison.Ordinal);
    }

    [Fact]
    public void TryDescribe_UsesTheSameClockWhenTheUserIsInThatZone()
    {
        var chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        Assert.Equal(
            "Central Time (US & Canada), UTC-6. Daytime there is about 7:00 AM–7:00 PM your time.",
            StreamDaylight.TryDescribe("America/Chicago", WinterUtc, chicago));
    }

    [Fact]
    public void TryDescribeBrief_UsesAShortZoneAndLocalDaytime()
    {
        Assert.Null(StreamDaylight.TryDescribeBrief(null, WinterUtc, Pacific));
        Assert.Null(StreamDaylight.TryDescribeBrief("Not/AZone", WinterUtc, Pacific));
        Assert.Equal(
            "Central · day 5:00 AM–5:00 PM",
            StreamDaylight.TryDescribeBrief("America/Chicago", WinterUtc, Pacific));
        Assert.Equal(
            "Central · day 5:00 AM–5:00 PM",
            StreamDaylight.TryDescribeBrief("America/Chicago", SummerUtc, Pacific));
        Assert.Equal(
            "Brisbane · day 1:00 PM–1:00 AM",
            StreamDaylight.TryDescribeBrief("Australia/Brisbane", WinterUtc, Pacific));
        Assert.Equal(
            "London · day 11:00 PM–11:00 AM",
            StreamDaylight.TryDescribeBrief("Europe/London", WinterUtc, Pacific));

        var melbourne = StreamDaylight.TryDescribeBrief("Australia/Melbourne", WinterUtc, Pacific);
        Assert.StartsWith("Melbourne · day ", melbourne, StringComparison.Ordinal);
        Assert.Contains("12:00 PM–12:00 AM", melbourne, StringComparison.Ordinal);
        Assert.DoesNotContain("Daytime there", melbourne, StringComparison.Ordinal);
    }

    [Fact]
    public void CatalogTooltip_AddsDaytimeWithoutChangingTheMenuLabel()
    {
        var stream = new CatalogStream
        {
            Id = "wolf",
            Name = "Wolf",
            Url = "https://www.youtube.com/@example/live",
            Notes = "Ely, Minnesota.",
            TimeZone = "America/Chicago"
        };
        var tip = CatalogMenuLayout.ToolTipBody(stream, WinterUtc, Pacific);
        Assert.StartsWith("Ely, Minnesota.\n", tip, StringComparison.Ordinal);
        Assert.Contains("5:00 AM–5:00 PM your time.", tip, StringComparison.Ordinal);

        var browse = CatalogMenuLayout.BrowseNotes(stream, WinterUtc, Pacific);
        Assert.Contains(stream.Url, browse, StringComparison.Ordinal);
        Assert.Contains("5:00 AM–5:00 PM your time.", browse, StringComparison.Ordinal);

        var unknown = new CatalogStream
        {
            Id = "wide",
            Name = "Wide",
            Url = stream.Url,
            Notes = "Several continents."
        };
        Assert.Equal("Several continents.", CatalogMenuLayout.ToolTipBody(unknown, WinterUtc, Pacific));
        var label = CatalogMenuLayout.LabelFor(stream, selectedStreamId: null, live: true);
        Assert.Equal(CatalogMenuLayout.LiveMark + "Wolf", label);
        Assert.DoesNotContain("Daytime", label, StringComparison.Ordinal);
    }

    [Fact]
    public void EmbeddedCatalog_SetsAZoneOnlyWhenTheSiteIsOneZone()
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["international-wolf-center-north"] = "America/Chicago",
            ["international-wolf-center"] = "America/Chicago",
            ["wolf-conservation-center"] = "America/New_York",
            ["raptor-resource-project"] = "America/Chicago",
            ["mpala-live"] = "Africa/Nairobi",
            ["ol-pejeta"] = "Africa/Nairobi",
            ["sheldrick-wildlife-trust"] = "Africa/Nairobi",
            ["painted-dog-conservation"] = "Africa/Harare",
            ["cheetah-conservation-fund"] = "Africa/Windhoek",
            ["sanparks"] = "Africa/Johannesburg",
            ["channel-islands-nps"] = "America/Los_Angeles",
            ["yellowstone-nps"] = "America/Denver",
            ["glacier-nps"] = "America/Denver",
            ["namibiacam"] = "Africa/Windhoek",
            ["phillip-island-nature-parks"] = "Australia/Melbourne",
            ["sea-eagle-cam"] = "Australia/Sydney",
            ["falconcam-project"] = "Australia/Sydney",
            ["australian-wildlife-cam-queensland"] = "Australia/Brisbane",
            ["oamaru-penguins"] = "Pacific/Auckland",
            ["northern-royal-albatross"] = "Pacific/Auckland",
            ["rspb"] = "Europe/London",
            ["scottish-seabird-centre"] = "Europe/London",
            ["monterey-bay-aquarium-live"] = "America/Los_Angeles",
            ["monterey-bay-aquarium-jelly"] = "America/Los_Angeles",
            ["georgia-aquarium"] = "America/New_York",
            ["shedd-aquarium"] = "America/Chicago",
            ["seattle-aquarium"] = "America/Los_Angeles",
            ["national-aquarium"] = "America/New_York",
            ["birch-aquarium"] = "America/Los_Angeles",
            ["mote-marine-laboratory"] = "America/New_York",
            ["california-academy"] = "America/Los_Angeles",
            ["vancouver-aquarium"] = "America/Vancouver",
            ["san-diego-zoo"] = "America/Los_Angeles",
            ["smithsonian-national-zoo"] = "America/New_York",
            ["houston-zoo"] = "America/Chicago",
            ["cincinnati-zoo"] = "America/New_York",
            ["oregon-zoo"] = "America/Los_Angeles",
            ["woodland-park-zoo"] = "America/Los_Angeles",
            ["lincoln-park-zoo"] = "America/Chicago",
            ["philadelphia-zoo"] = "America/New_York",
            ["chester-zoo"] = "Europe/London",
            ["zoos-victoria"] = "Australia/Melbourne",
            ["kansas-city-zoo"] = "America/Chicago"
        };
        var skipped = new[]
        {
            "dustups-texas",
            "explore-org",
            "explore-africa",
            "explore-live-nature-cams",
            "cornell-lab-bird-cams",
            "africam",
            "wildearth",
            "american-eagle-foundation",
            "explore-great-apes",
            "the-nature-conservancy",
            "wwf-international",
            "african-wildlife-foundation",
            "us-fish-and-wildlife"
        };

        var streams = new StreamCatalogService().FamilyFriendlyCategories
            .SelectMany(category => category.Streams)
            .ToList();
        var zoned = streams.Where(stream => stream.TimeZone is not null).ToDictionary(stream => stream.Id, stream => stream.TimeZone!);
        Assert.Equal(expected, zoned);
        foreach (var id in skipped)
        {
            Assert.Null(streams.Single(stream => stream.Id == id).TimeZone);
        }

        Assert.Equal(streams.Count, expected.Count + skipped.Length);
    }
}
