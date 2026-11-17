using System.IO;
using System.Reflection;
using System.Text.Json;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

public sealed class StreamCatalogService
{
    public const string DefaultLiveUrl = "https://www.youtube.com/@dustupstexas/live";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly StreamCatalogDocument _document;

    public StreamCatalogService()
    {
        _document = LoadEmbeddedOrFallback();
    }

    public StreamCatalogDocument Document => _document;

    public IEnumerable<StreamCategory> FamilyFriendlyCategories =>
        _document.Categories
            .Where(c => c.FamilyFriendly)
            .Select(c => new StreamCategory
            {
                Id = c.Id,
                Name = c.Name,
                FamilyFriendly = true,
                Streams = c.Streams
                    .Where(s => !string.IsNullOrWhiteSpace(s.Id) && !string.IsNullOrWhiteSpace(s.Url))
                    .ToList()
            })
            .Where(c => c.Streams.Count > 0);

    public CatalogStream? GetDefaultStream()
    {
        var id = _document.DefaultStreamId;
        return FindById(id) ?? FindByUrl(DefaultLiveUrl) ?? FamilyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault();
    }

    public CatalogStream? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return FamilyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public CatalogStream? FindByUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return FamilyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault(s => string.Equals(s.Url, url.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public string ResolveStartupUrl(AppSettings settings, out CatalogStream? matched)
    {
        matched = null;

        if (!string.IsNullOrWhiteSpace(settings.SelectedStreamId))
        {
            matched = FindById(settings.SelectedStreamId);
            if (matched is not null)
            {
                return matched.Url;
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.LastUrl))
        {
            matched = FindByUrl(settings.LastUrl);
            return settings.LastUrl.Trim();
        }

        matched = GetDefaultStream();
        return matched?.Url ?? DefaultLiveUrl;
    }

    private static StreamCatalogDocument LoadEmbeddedOrFallback()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("stream-catalog.json", StringComparison.OrdinalIgnoreCase));

            if (resourceName is not null)
            {
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is not null)
                {
                    using var reader = new StreamReader(stream);
                    var json = reader.ReadToEnd();
                    var doc = JsonSerializer.Deserialize<StreamCatalogDocument>(json, JsonOptions);
                    if (doc is not null && doc.Categories.Count > 0)
                    {
                        AppLog.Info($"Loaded stream catalog resource '{resourceName}' with {doc.Categories.Sum(c => c.Streams.Count)} streams.");
                        return doc;
                    }
                }
            }

            // Prefer loose file next to the exe during development.
            var loose = Path.Combine(AppContext.BaseDirectory, "Catalog", "stream-catalog.json");
            if (File.Exists(loose))
            {
                var json = File.ReadAllText(loose);
                var doc = JsonSerializer.Deserialize<StreamCatalogDocument>(json, JsonOptions);
                if (doc is not null)
                {
                    AppLog.Info($"Loaded stream catalog file '{loose}'.");
                    return doc;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to load stream catalog; using built-in fallback.", ex);
        }

        return CreateFallback();
    }

    private static StreamCatalogDocument CreateFallback() => new()
    {
        Version = 1,
        DefaultStreamId = "dustups-texas",
        Categories =
        {
            new StreamCategory
            {
                Id = "wildlife-habitat-restoration",
                Name = "Wildlife & Habitat Restoration",
                FamilyFriendly = true,
                Streams =
                {
                    new CatalogStream
                    {
                        Id = "dustups-texas",
                        Name = "Dust Ups Texas",
                        Url = DefaultLiveUrl,
                        ChannelId = "UCtS1N_L0t-q04aAS642vT-A",
                        Notes = "West Texas habitat restoration livestreams (fallback catalog)."
                    }
                }
            }
        }
    };
}
