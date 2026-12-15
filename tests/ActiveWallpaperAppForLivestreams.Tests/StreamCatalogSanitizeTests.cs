using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class StreamCatalogSanitizeTests
{
    private const string ValidChannelId = "UCuH95ifiMkXSCEj5TEdc_Cw";
    private const string ValidLiveUrl = "https://www.youtube.com/watch?v=OKsSl9Rs4Cg";

    [Fact]
    public void Sanitize_DropsNonFamilyFriendlyCategories()
    {
        var raw = new StreamCatalogDocument
        {
            Version = 1,
            DefaultStreamId = "good",
            Categories =
            {
                new StreamCategory
                {
                    Id = "adult",
                    Name = "Not FF",
                    FamilyFriendly = false,
                    Streams =
                    {
                        new CatalogStream
                        {
                            Id = "bad",
                            Name = "Bad",
                            Url = ValidLiveUrl,
                            ChannelId = ValidChannelId
                        }
                    }
                },
                new StreamCategory
                {
                    Id = "wildlife",
                    Name = "Wildlife",
                    FamilyFriendly = true,
                    Streams =
                    {
                        new CatalogStream
                        {
                            Id = "good",
                            Name = "Good",
                            Url = ValidLiveUrl,
                            ChannelId = ValidChannelId
                        }
                    }
                }
            }
        };

        var sanitized = StreamCatalogService.Sanitize(raw);

        Assert.Single(sanitized.Categories);
        Assert.Equal("wildlife", sanitized.Categories[0].Id);
        Assert.True(sanitized.Categories[0].FamilyFriendly);
        Assert.Equal("good", sanitized.DefaultStreamId);
    }

    [Fact]
    public void Sanitize_DropsStreamsWithInvalidUrls()
    {
        var raw = new StreamCatalogDocument
        {
            Version = 1,
            DefaultStreamId = "keep",
            Categories =
            {
                new StreamCategory
                {
                    Id = "wildlife",
                    Name = "Wildlife",
                    FamilyFriendly = true,
                    Streams =
                    {
                        new CatalogStream
                        {
                            Id = "keep",
                            Name = "Keep",
                            Url = ValidLiveUrl,
                            ChannelId = ValidChannelId
                        },
                        new CatalogStream
                        {
                            Id = "drop-empty",
                            Name = "Empty URL",
                            Url = "  "
                        },
                        new CatalogStream
                        {
                            Id = "drop-host",
                            Name = "Bad host",
                            Url = "https://example.com/live"
                        }
                    }
                }
            }
        };

        var sanitized = StreamCatalogService.Sanitize(raw);

        Assert.Single(sanitized.Categories);
        Assert.Single(sanitized.Categories[0].Streams);
        Assert.Equal("keep", sanitized.Categories[0].Streams[0].Id);
    }

    [Fact]
    public void Sanitize_DropsAnUnknownTimeZoneAndKeepsTheStream()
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
                            Url = ValidLiveUrl,
                            ChannelId = ValidChannelId,
                            TimeZone = "Not/AZone"
                        },
                        new CatalogStream
                        {
                            Id = "b",
                            Name = "B",
                            Url = "https://www.youtube.com/@explore/live",
                            ChannelId = "UC-zurjw5Z2hYYtBR1cO4FHA",
                            TimeZone = "  America/Chicago  "
                        }
                    }
                }
            }
        };

        var sanitized = StreamCatalogService.Sanitize(raw);
        Assert.Null(sanitized.Categories[0].Streams[0].TimeZone);
        Assert.Equal("a", sanitized.Categories[0].Streams[0].Id);
        Assert.Equal("America/Chicago", sanitized.Categories[0].Streams[1].TimeZone);
    }

    [Fact]
    public void Sanitize_EmptyAfterFilter_UsesFallback()
    {
        var raw = new StreamCatalogDocument
        {
            Version = 1,
            DefaultStreamId = "gone",
            Categories =
            {
                new StreamCategory
                {
                    Id = "broken",
                    Name = "Broken",
                    FamilyFriendly = true,
                    Streams =
                    {
                        new CatalogStream
                        {
                            Id = "gone",
                            Name = "Gone",
                            Url = "https://example.com/not-youtube"
                        }
                    }
                }
            }
        };

        var sanitized = StreamCatalogService.Sanitize(raw);

        Assert.NotEmpty(sanitized.Categories);
        Assert.Contains(
            sanitized.Categories.SelectMany(c => c.Streams),
            s => string.Equals(s.Id, "dustups-texas", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("dustups-texas", sanitized.DefaultStreamId);
    }

    [Fact]
    public void EmbeddedCatalog_LoadsFamilyFriendlyStreams()
    {
        var service = new StreamCatalogService();

        Assert.NotEmpty(service.FamilyFriendlyCategories);
        Assert.All(service.FamilyFriendlyCategories, c => Assert.True(c.FamilyFriendly));
        var streams = service.FamilyFriendlyCategories.SelectMany(c => c.Streams).ToList();
        Assert.True(streams.Count >= 30, $"expected a long nature catalog, got {streams.Count}");
        Assert.Equal(streams.Count, streams.Select(s => s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(streams, s => s.Id == "monterey-bay-aquarium-live"
            && s.ChannelId == "UCnM5iMGiKsZg-iOlIO2ZkdQ");
        Assert.All(streams, stream =>
        {
            Assert.Matches("^UC[\\w-]{22}$", stream.ChannelId);
            Assert.True(
                YouTubeUrlHelper.TryResolve(stream.Url, muted: true, stream.ChannelId, out var target, out var error),
                error);
            Assert.True(target.IsOfficialEmbed, stream.Id);
            Assert.True(target.Kind is "video-embed" or "channel-live-embed", stream.Id);
        });
        Assert.Equal("dustups-texas", service.GetDefaultStream()?.Id);

        var blank = service.ResolveStartupUrl(
            new AppSettings
            {
                NoLiveStream = true,
                LastUrl = "https://www.youtube.com/watch?v=OKsSl9Rs4Cg",
                SelectedStreamId = "dustups-texas"
            },
            out var matched);
        Assert.Equal(string.Empty, blank);
        Assert.Null(matched);

        var fallback = service.ResolveStartupUrl(
            new AppSettings { LastUrl = "https://www.youtube.com/watch?v=%ZZ" },
            out var fallbackMatch);
        Assert.Equal("dustups-texas", fallbackMatch?.Id);
        Assert.Contains("OKsSl9Rs4Cg", fallback, StringComparison.Ordinal);
        Assert.Equal(StreamCatalogService.DefaultLiveUrl, service.GetDefaultStream()?.Url);
    }

    [Theory]
    [InlineData("https://www.youtube.com/live/OKsSl9Rs4Cg?si=abc123", "dustups-texas")]
    [InlineData("https://youtu.be/deRE0lmDDu4?feature=share", "international-wolf-center-north")]
    [InlineData("https://www.youtube.com/shorts/OMlf71t2oV0", "monterey-bay-aquarium-jelly")]
    public void FindByUrl_MatchesAliasAndDropsTracking(string url, string expectedId)
    {
        var service = new StreamCatalogService();
        var found = service.FindByUrl(url);
        Assert.Equal(expectedId, found?.Id);
    }
}
