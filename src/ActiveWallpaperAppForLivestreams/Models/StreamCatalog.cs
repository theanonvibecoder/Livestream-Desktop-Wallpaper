namespace ActiveWallpaperAppForLivestreams.Models;

public sealed class StreamCatalogDocument
{
    public int Version { get; set; } = 1;

    public string DefaultStreamId { get; set; } = "dustups-texas";

    public List<StreamCategory> Categories { get; set; } = new();
}

public sealed class StreamCategory
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>MVP only ships Family Friendly categories.</summary>
    public bool FamilyFriendly { get; set; } = true;

    public List<CatalogStream> Streams { get; set; } = new();
}

public sealed class CatalogStream
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Canonical watch/live URL shown to the user and persisted.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Optional UC… id for youtube.com/embed/live_stream?channel=…</summary>
    public string? ChannelId { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// IANA time zone of the camera site, such as <c>America/Chicago</c>.
    /// Empty when the channel covers more than one zone or the site is not known.
    /// </summary>
    public string? TimeZone { get; set; }

    /// <summary>
    /// Optional https donation page for this project. Empty when the project has no public donation page
    /// we could verify. The tray shows it only while this stream is playing.
    /// </summary>
    public string? DonationUrl { get; set; }

    /// <summary>
    /// Optional https page about this project. The tray shows it only while this stream is playing,
    /// donations are compiled in, and there is no donation link. Same address rules as <see cref="DonationUrl"/>.
    /// </summary>
    public string? AboutUrl { get; set; }
}
