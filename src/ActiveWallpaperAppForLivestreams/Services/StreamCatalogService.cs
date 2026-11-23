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
    private readonly IReadOnlyList<StreamCategory> _familyFriendlyCategories;

    public StreamCatalogService()
        : this(LoadEmbeddedOrFallback())
    {
    }

    /// <summary>Test/dev hook: construct from a raw document (runs <see cref="Sanitize"/>).</summary>
    internal StreamCatalogService(StreamCatalogDocument raw)
    {
        _document = Sanitize(raw);
        _familyFriendlyCategories = _document.Categories;
        AppLog.Info(
            $"Catalog ready: {_familyFriendlyCategories.Count} Family Friendly categories, " +
            $"{_familyFriendlyCategories.Sum(c => c.Streams.Count)} streams.");
    }

    public StreamCatalogDocument Document => _document;

    public IReadOnlyList<StreamCategory> FamilyFriendlyCategories => _familyFriendlyCategories;

    public CatalogStream? GetDefaultStream()
    {
        var id = _document.DefaultStreamId;
        return FindById(id) ?? FindByUrl(DefaultLiveUrl) ?? _familyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault();
    }

    public CatalogStream? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return _familyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public CatalogStream? FindByUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var needle = NormalizeUrlKey(url);
        return _familyFriendlyCategories
            .SelectMany(c => c.Streams)
            .FirstOrDefault(s => string.Equals(NormalizeUrlKey(s.Url), needle, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeUrlKey(string url)
    {
        var trimmed = url.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "https://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return trimmed.TrimEnd('/');
        }

        var builder = new UriBuilder(uri)
        {
            Scheme = "https",
            Port = -1,
            Fragment = string.Empty
        };
        var path = builder.Path.TrimEnd('/');
        builder.Path = string.IsNullOrEmpty(path) ? "/" : path;
        // Ignore mute/autoplay query noise when matching catalog entries.
        if (!string.IsNullOrEmpty(builder.Query))
        {
            var keep = builder.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(p =>
                {
                    var name = p.Split('=')[0];
                    return name is not "autoplay" and not "mute" and not "controls" and not "rel"
                        and not "modestbranding" and not "playsinline" and not "enablejsapi";
                });
            builder.Query = string.Join('&', keep);
        }

        return builder.Uri.ToString().TrimEnd('/');
    }

    public bool IsFamilyFriendlyStream(CatalogStream? stream) =>
        stream is not null && FindById(stream.Id) is not null;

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
            var last = settings.LastUrl.Trim();
            matched = FindByUrl(last);
            if (YouTubeUrlHelper.TryResolve(last, muted: true, matched?.ChannelId, out _, out _))
            {
                return last;
            }

            AppLog.Warn($"Persisted LastUrl failed YouTube validation; falling back to catalog default.");
        }

        matched = GetDefaultStream();
        return matched?.Url ?? DefaultLiveUrl;
    }

    internal static StreamCatalogDocument Sanitize(StreamCatalogDocument raw)
    {
        var categories = new List<StreamCategory>();
        foreach (var category in raw.Categories)
        {
            if (!category.FamilyFriendly)
            {
                AppLog.Warn($"Skipping non–Family Friendly catalog category '{category.Id}'.");
                continue;
            }

            var streams = new List<CatalogStream>();
            foreach (var stream in category.Streams)
            {
                if (string.IsNullOrWhiteSpace(stream.Id) || string.IsNullOrWhiteSpace(stream.Url))
                {
                    AppLog.Warn($"Skipping incomplete catalog stream in '{category.Id}'.");
                    continue;
                }

                if (!YouTubeUrlHelper.TryResolve(stream.Url, muted: true, stream.ChannelId, out _, out var error))
                {
                    AppLog.Warn($"Skipping catalog stream '{stream.Id}': {error}");
                    continue;
                }

                streams.Add(stream);
            }

            if (streams.Count == 0)
            {
                continue;
            }

            categories.Add(new StreamCategory
            {
                Id = string.IsNullOrWhiteSpace(category.Id) ? "category" : category.Id,
                Name = string.IsNullOrWhiteSpace(category.Name) ? category.Id : category.Name,
                FamilyFriendly = true,
                Streams = streams
            });
        }

        if (categories.Count == 0)
        {
            AppLog.Warn("Catalog sanitized to empty; using built-in fallback.");
            return CreateFallback();
        }

        var defaultId = raw.DefaultStreamId;
        if (categories.SelectMany(c => c.Streams).All(s => !string.Equals(s.Id, defaultId, StringComparison.OrdinalIgnoreCase)))
        {
            defaultId = categories[0].Streams[0].Id;
        }

        return new StreamCatalogDocument
        {
            Version = raw.Version <= 0 ? 1 : raw.Version,
            DefaultStreamId = defaultId,
            Categories = categories
        };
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
                        AppLog.Info($"Loaded stream catalog resource '{resourceName}'.");
                        return doc;
                    }
                }
            }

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
